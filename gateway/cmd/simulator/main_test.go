package main_test

import (
	"context"
	"fmt"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strings"
	"sync"
	"testing"
)

var (
	buildOnce sync.Once
	binary    string
	buildErr  error
	binDir    string
)

func TestMain(m *testing.M) {
	dir, err := os.MkdirTemp("", "simulator-smoke-")
	if err != nil {
		fmt.Fprintf(os.Stderr, "创建临时目录失败：%v\n", err)
		os.Exit(1)
	}
	binDir = dir
	code := m.Run()
	if err := os.RemoveAll(binDir); err != nil {
		fmt.Fprintf(os.Stderr, "清理临时目录失败：%v\n", err)
	}
	os.Exit(code)
}

func simulatorBinary(t *testing.T) string {
	t.Helper()
	buildOnce.Do(func() {
		name := "simulator"
		if runtime.GOOS == "windows" {
			name += ".exe"
		}
		binary = filepath.Join(binDir, name)
		cmd := exec.CommandContext(context.Background(), "go", "build", "-o", binary, ".") // #nosec G204 -- 测试构建自己的模拟器二进制
		output, err := cmd.CombinedOutput()
		if err != nil {
			buildErr = fmt.Errorf("构建模拟器失败：%w\n%s", err, output)
		}
	})
	if buildErr != nil {
		t.Fatal(buildErr)
	}
	return binary
}

func TestSimulatorOnlyPrintsUsage(t *testing.T) {
	t.Parallel()

	cmd := exec.CommandContext(context.Background(), simulatorBinary(t)) // #nosec G204 -- 测试运行自己构建的模拟器二进制
	output, err := cmd.CombinedOutput()
	if err != nil {
		t.Fatalf("模拟器退出错误：%v，输出：%s", err, output)
	}
	if !strings.Contains(string(output), "用法") {
		t.Fatalf("模拟器未输出用法：%s", output)
	}
}
