package config_test

import (
	"log/slog"
	"os"
	"path/filepath"
	"strings"
	"testing"
	"wewant-iot/gateway/internal/platform/config"
)

func writeConfig(t *testing.T, content string) string {
	t.Helper()
	path := filepath.Join(t.TempDir(), "gateway.json")
	if err := os.WriteFile(path, []byte(content), 0o600); err != nil {
		t.Fatalf("写入测试配置失败：%v", err)
	}
	return path
}

func TestLoadAppliesDefaults(t *testing.T) {
	t.Parallel()

	cfg, err := config.Load(writeConfig(t, `{}`))
	if err != nil {
		t.Fatalf("Load 返回错误：%v", err)
	}
	if cfg.Log.Level != "info" {
		t.Fatalf("默认日志级别 = %q，期望 info", cfg.Log.Level)
	}
	if cfg.Level() != slog.LevelInfo {
		t.Fatalf("默认解析级别 = %v，期望 info", cfg.Level())
	}
	if cfg.Admin.Listen != "" {
		t.Fatalf("默认 admin 监听 = %q，期望关闭", cfg.Admin.Listen)
	}
	if !cfg.Admin.Pprof {
		t.Fatal("默认 pprof 期望开启")
	}
}

func TestLoadParsesRecognizedKeys(t *testing.T) {
	t.Parallel()

	path := writeConfig(t, `{
		"log": {"level": "debug"},
		"admin": {"listen": "127.0.0.1:9090", "pprof": false}
	}`)
	cfg, err := config.Load(path)
	if err != nil {
		t.Fatalf("Load 返回错误：%v", err)
	}
	if cfg.Log.Level != "debug" {
		t.Fatalf("日志级别 = %q，期望 debug", cfg.Log.Level)
	}
	if cfg.Level() != slog.LevelDebug {
		t.Fatalf("解析级别 = %v，期望 debug", cfg.Level())
	}
	if cfg.Admin.Listen != "127.0.0.1:9090" {
		t.Fatalf("admin 监听 = %q", cfg.Admin.Listen)
	}
	if cfg.Admin.Pprof {
		t.Fatal("pprof 期望按配置关闭")
	}
}

func TestLoadRejectsUnknownKeys(t *testing.T) {
	t.Parallel()

	cases := map[string]string{
		"顶层":    `{"bogus": true}`,
		"日志组":   `{"log": {"levels": "debug"}}`,
		"admin": `{"admin": {"bind": "127.0.0.1:1"}}`,
	}
	for name, content := range cases {
		t.Run(name, func(t *testing.T) {
			t.Parallel()
			_, err := config.Load(writeConfig(t, content))
			if err == nil {
				t.Fatal("未知键未使加载失败")
			}
			if !strings.Contains(err.Error(), "unknown field") {
				t.Fatalf("错误 = %v，期望指出未知键", err)
			}
		})
	}
}

func TestLoadRejectsInvalidValues(t *testing.T) {
	t.Parallel()

	cases := map[string]string{
		"level":             `{"log": {"level": "verbose"}}`,
		"missing-port":      `{"admin": {"listen": "127.0.0.1"}}`,
		"missing-host":      `{"admin": {"listen": ":9090"}}`,
		"non-numeric-port":  `{"admin": {"listen": "127.0.0.1:http"}}`,
		"port-out-of-range": `{"admin": {"listen": "127.0.0.1:70000"}}`,
		"non-loopback":      `{"admin": {"listen": "0.0.0.0:9090"}}`,
		"private-address":   `{"admin": {"listen": "192.168.0.10:9090"}}`,
		"pprof-non-bool":    `{"admin": {"pprof": "yes"}}`,
	}
	for name, content := range cases {
		t.Run(name, func(t *testing.T) {
			t.Parallel()
			if _, err := config.Load(writeConfig(t, content)); err == nil {
				t.Fatal("非法取值未使加载失败")
			}
		})
	}
}

func TestLoadAcceptsLoopbackListenAddresses(t *testing.T) {
	t.Parallel()

	for _, listen := range []string{"localhost:9090", "127.0.0.1:9090", "[::1]:9090", "127.0.0.1:0"} {
		if _, err := config.Load(writeConfig(t, `{"admin": {"listen": "`+listen+`"}}`)); err != nil {
			t.Fatalf("回环地址 %q 被拒绝：%v", listen, err)
		}
	}
}

func TestLoadRejectsUnsafeJSON(t *testing.T) {
	t.Parallel()

	cases := map[string]string{
		"empty-file":       ``,
		"null-root":        `null`,
		"trailing-content": `{}{}`,
		"truncated":        `{"log":`,
	}
	for name, content := range cases {
		t.Run(name, func(t *testing.T) {
			t.Parallel()
			if _, err := config.Load(writeConfig(t, content)); err == nil {
				t.Fatal("不安全 JSON 未使加载失败")
			}
		})
	}

	if _, err := config.Load(filepath.Join(t.TempDir(), "absent.json")); err == nil {
		t.Fatal("缺失配置文件未使加载失败")
	}
	if _, err := config.Load(""); err == nil {
		t.Fatal("空路径未使加载失败")
	}
}

func TestLoadAppliesEnvironmentLeafOverrides(t *testing.T) {
	path := writeConfig(t, `{
		"log": {"level": "warn"},
		"admin": {"listen": "127.0.0.1:9090", "pprof": true}
	}`)
	t.Setenv("WEWANT_GATEWAY_LOG_LEVEL", "info")
	t.Setenv("WEWANT_GATEWAY_ADMIN_LISTEN", "127.0.0.1:0")
	t.Setenv("WEWANT_GATEWAY_ADMIN_PPROF", "false")

	cfg, err := config.Load(path)
	if err != nil {
		t.Fatalf("Load 返回错误：%v", err)
	}
	if cfg.Log.Level != "info" {
		t.Fatalf("日志级别 = %q，期望环境变量覆盖为 info", cfg.Log.Level)
	}
	if cfg.Admin.Listen != "127.0.0.1:0" {
		t.Fatalf("admin 监听 = %q，期望环境变量覆盖", cfg.Admin.Listen)
	}
	if cfg.Admin.Pprof {
		t.Fatal("pprof 期望被环境变量覆盖为 false")
	}

	t.Setenv("WEWANT_GATEWAY_ADMIN_LISTEN", "")
	cfg, err = config.Load(path)
	if err != nil {
		t.Fatalf("空 admin.listen 应被接受：%v", err)
	}
	if cfg.Admin.Listen != "" {
		t.Fatalf("admin 监听 = %q，期望空值关闭 admin 面", cfg.Admin.Listen)
	}
}

func TestLoadRejectsInvalidEnvironment(t *testing.T) {
	path := writeConfig(t, `{}`)

	t.Setenv("WEWANT_GATEWAY_ADMIN_PPROF", "maybe")
	if _, err := config.Load(path); err == nil {
		t.Fatal("非法 pprof 环境变量未使加载失败")
	}

	t.Setenv("WEWANT_GATEWAY_ADMIN_PPROF", "")
	t.Setenv("WEWANT_GATEWAY_LOG_LEVEL", "")
	if _, err := config.Load(path); err == nil {
		t.Fatal("空日志级别环境变量未使加载失败")
	}
}
