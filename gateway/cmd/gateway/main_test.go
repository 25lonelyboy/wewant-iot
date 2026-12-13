package main_test

import (
	"bufio"
	"context"
	"encoding/json"
	"errors"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strings"
	"sync"
	"syscall"
	"testing"
	"time"
)

var (
	smokeDir  string
	buildOnce sync.Once
	binary    string
	buildErr  error
)

func TestMain(m *testing.M) {
	dir, err := os.MkdirTemp("", "gateway-smoke-")
	if err != nil {
		fmt.Fprintf(os.Stderr, "创建临时目录失败：%v\n", err)
		os.Exit(1)
	}
	smokeDir = dir
	code := m.Run()
	if err := os.RemoveAll(smokeDir); err != nil {
		fmt.Fprintf(os.Stderr, "清理临时目录失败：%v\n", err)
	}
	os.Exit(code)
}

func gatewayBinary(t *testing.T) string {
	t.Helper()
	buildOnce.Do(func() {
		name := "gateway"
		if runtime.GOOS == "windows" {
			name += ".exe"
		}
		binary = filepath.Join(smokeDir, name)
		cmd := exec.CommandContext(context.Background(), "go", "build", "-o", binary, ".") // #nosec G204 -- 测试构建自己的网关二进制
		output, err := cmd.CombinedOutput()
		if err != nil {
			buildErr = fmt.Errorf("构建网关失败：%w\n%s", err, output)
		}
	})
	if buildErr != nil {
		t.Fatal(buildErr)
	}
	return binary
}

func writeConfig(t *testing.T, content string) string {
	t.Helper()
	path := filepath.Join(t.TempDir(), "gateway.json")
	if err := os.WriteFile(path, []byte(content), 0o600); err != nil {
		t.Fatalf("写入测试配置失败：%v", err)
	}
	return path
}

func runGateway(t *testing.T, args ...string) (int, string) {
	t.Helper()
	ctx, cancel := context.WithTimeout(context.Background(), 20*time.Second)
	defer cancel()
	cmd := exec.CommandContext(ctx, gatewayBinary(t), args...) // #nosec G204 -- 测试运行自己构建的网关二进制
	cmd.Env = os.Environ()
	output, err := cmd.CombinedOutput()
	if ctx.Err() != nil {
		t.Fatalf("网关未在超时内退出，输出：%s", output)
	}
	code := cmd.ProcessState.ExitCode()
	if err != nil && code == 0 {
		t.Fatalf("运行网关失败：%v，输出：%s", err, output)
	}
	return code, string(output)
}

func singleRecord(t *testing.T, output string) map[string]any {
	t.Helper()
	var records []map[string]any
	for _, line := range strings.Split(strings.TrimSpace(output), "\n") {
		if line == "" {
			continue
		}
		var record map[string]any
		if err := json.Unmarshal([]byte(line), &record); err != nil {
			t.Fatalf("输出行不是 JSON：%q", line)
		}
		records = append(records, record)
	}
	if len(records) != 1 {
		t.Fatalf("日志记录数 = %d，期望 1：%s", len(records), output)
	}
	return records[0]
}

func assertBoundaryRecord(t *testing.T, record map[string]any, category string) {
	t.Helper()
	if record["level"] != "ERROR" {
		t.Fatalf("级别 = %v，期望 ERROR", record["level"])
	}
	if record["category"] != category {
		t.Fatalf("类别 = %v，期望 %s", record["category"], category)
	}
	if record["component"] != "gateway" {
		t.Fatalf("组件字段 = %v，期望 gateway", record["component"])
	}
	timestamp, ok := record["time"].(string)
	if !ok || !strings.HasSuffix(timestamp, "Z") {
		t.Fatalf("时间戳 = %v，期望 UTC 的 RFC3339", record["time"])
	}
}

func TestRejectsConfigWithUnknownKey(t *testing.T) {
	t.Parallel()

	code, output := runGateway(t, "-config", writeConfig(t, `{"bogus": true}`))
	if code != 1 {
		t.Fatalf("退出码 = %d，期望 1", code)
	}
	assertBoundaryRecord(t, singleRecord(t, output), "config")
	if !strings.Contains(output, "unknown field") {
		t.Fatalf("输出未指出未知键：%s", output)
	}
}

func TestRejectsConfigWithInvalidValue(t *testing.T) {
	t.Parallel()

	code, output := runGateway(t, "-config", writeConfig(t, `{"log": {"level": "verbose"}}`))
	if code != 1 {
		t.Fatalf("退出码 = %d，期望 1", code)
	}
	assertBoundaryRecord(t, singleRecord(t, output), "config")
}

func TestRejectsMissingConfigFlag(t *testing.T) {
	t.Parallel()

	code, output := runGateway(t)
	if code != 1 {
		t.Fatalf("退出码 = %d，期望 1", code)
	}
	assertBoundaryRecord(t, singleRecord(t, output), "config")
}

func TestRejectsNonLoopbackAdminListen(t *testing.T) {
	t.Parallel()

	code, output := runGateway(t, "-config", writeConfig(t, `{"admin": {"listen": "0.0.0.0:9090"}}`))
	if code != 1 {
		t.Fatalf("退出码 = %d，期望 1", code)
	}
	assertBoundaryRecord(t, singleRecord(t, output), "config")
}

func TestRejectsInvalidEnvironment(t *testing.T) {
	t.Setenv("WEWANT_GATEWAY_ADMIN_PPROF", "maybe")

	code, output := runGateway(t, "-config", writeConfig(t, `{}`))
	if code != 1 {
		t.Fatalf("退出码 = %d，期望 1", code)
	}
	assertBoundaryRecord(t, singleRecord(t, output), "config")
}

type session struct {
	cmd   *exec.Cmd
	lines chan string
	done  chan error
}

func startGateway(t *testing.T, args ...string) *session {
	t.Helper()
	cmd := exec.CommandContext(context.Background(), gatewayBinary(t), args...) // #nosec G204 -- 测试运行自己构建的网关二进制
	cmd.Env = os.Environ()
	cmd.Stderr = os.Stderr
	stdout, err := cmd.StdoutPipe()
	if err != nil {
		t.Fatalf("建立标准输出管道失败：%v", err)
	}
	if err := cmd.Start(); err != nil {
		t.Fatalf("启动网关失败：%v", err)
	}

	lines := make(chan string, 100)
	go func() {
		defer close(lines)
		scanner := bufio.NewScanner(stdout)
		for scanner.Scan() {
			lines <- scanner.Text()
		}
	}()
	done := make(chan error, 1)
	go func() { done <- cmd.Wait() }()

	s := &session{cmd: cmd, lines: lines, done: done}
	t.Cleanup(func() { _ = cmd.Process.Kill() })
	return s
}

func startupRecord(t *testing.T, s *session) map[string]any {
	t.Helper()
	timer := time.NewTimer(10 * time.Second)
	defer timer.Stop()
	for {
		select {
		case line, ok := <-s.lines:
			if !ok {
				t.Fatal("网关输出结束，未等到启动记录")
			}
			var record map[string]any
			if err := json.Unmarshal([]byte(line), &record); err != nil {
				t.Fatalf("输出行不是 JSON：%q", line)
			}
			if record["component"] == "gateway" && record["version"] != nil {
				return record
			}
		case <-timer.C:
			t.Fatal("等待启动记录超时")
		}
	}
}

func (s *session) wait(t *testing.T, timeout time.Duration) int {
	t.Helper()
	select {
	case err := <-s.done:
		if err == nil {
			return 0
		}
		var exit *exec.ExitError
		if errors.As(err, &exit) {
			return exit.ExitCode()
		}
		t.Fatalf("等待网关退出失败：%v", err)
		return -1
	case <-time.After(timeout):
		t.Fatal("网关未在限时内退出")
		return -1
	}
}

func TestStartsAndLogsStartup(t *testing.T) {
	t.Parallel()

	s := startGateway(t, "-config", writeConfig(t, `{"log": {"level": "info"}}`))
	record := startupRecord(t, s)

	if record["level"] != "INFO" {
		t.Fatalf("启动记录级别 = %v，期望 INFO", record["level"])
	}
	timestamp, ok := record["time"].(string)
	if !ok || !strings.HasSuffix(timestamp, "Z") {
		t.Fatalf("启动记录时间戳 = %v，期望 UTC 的 RFC3339", record["time"])
	}
	for _, key := range []string{"version", "commit", "go", "log_level", "admin_listen", "admin_pprof"} {
		if _, ok := record[key]; !ok {
			t.Fatalf("启动记录缺少 %q 字段：%v", key, record)
		}
	}
	if record["log_level"] != "info" {
		t.Fatalf("生效日志级别 = %v，期望 info", record["log_level"])
	}
	if record["admin_listen"] != "" {
		t.Fatalf("生效 admin 监听 = %v，期望空值关闭 admin 面", record["admin_listen"])
	}
	for _, key := range []string{"version", "commit", "go"} {
		if value, ok := record[key].(string); !ok || value == "" {
			t.Fatalf("启动记录字段 %q = %v，期望非空", key, record[key])
		}
	}

	_ = s.cmd.Process.Kill()
}

func TestEnvironmentOverridesConfigLeaf(t *testing.T) {
	t.Setenv("WEWANT_GATEWAY_LOG_LEVEL", "info")
	t.Setenv("WEWANT_GATEWAY_ADMIN_LISTEN", "127.0.0.1:0")

	cfg := writeConfig(t, `{"log": {"level": "warn"}, "admin": {"listen": "127.0.0.1:9090"}}`)
	s := startGateway(t, "-config", cfg)
	record := startupRecord(t, s)

	if record["log_level"] != "info" {
		t.Fatalf("生效日志级别 = %v，期望环境变量覆盖为 info", record["log_level"])
	}
	if record["admin_listen"] != "127.0.0.1:0" {
		t.Fatalf("生效 admin 监听 = %v，期望环境变量覆盖", record["admin_listen"])
	}

	_ = s.cmd.Process.Kill()
}

func TestSignalsExitZeroWithinTenSeconds(t *testing.T) {
	t.Parallel()

	if runtime.GOOS == "windows" {
		t.Skip("Windows 不支持向子进程发送 SIGTERM/SIGINT，由 Linux CI 覆盖")
	}
	cases := []struct {
		name   string
		signal os.Signal
	}{
		{"SIGTERM", syscall.SIGTERM},
		{"SIGINT", os.Interrupt},
	}
	for _, c := range cases {
		t.Run(c.name, func(t *testing.T) {
			s := startGateway(t, "-config", writeConfig(t, `{}`))
			startupRecord(t, s)

			started := time.Now()
			if err := s.cmd.Process.Signal(c.signal); err != nil {
				t.Fatalf("发送 %s 失败：%v", c.name, err)
			}
			if code := s.wait(t, 12*time.Second); code != 0 {
				t.Fatalf("退出码 = %d，期望 0", code)
			}
			if elapsed := time.Since(started); elapsed >= 10*time.Second {
				t.Fatalf("停机耗时 %v，期望 10 秒内", elapsed)
			}
		})
	}
}
