package logging_test

import (
	"bytes"
	"encoding/json"
	"log/slog"
	"slices"
	"strings"
	"testing"
	"wewant-iot/gateway/internal/platform/logging"
)

func TestNewWritesJSONWithUTCComponent(t *testing.T) {
	t.Parallel()

	var buf bytes.Buffer
	logger := logging.New(&buf, slog.LevelInfo)
	logger.Info("测试记录", "component", "gateway")

	var record map[string]any
	if err := json.Unmarshal(buf.Bytes(), &record); err != nil {
		t.Fatalf("日志不是单行 JSON：%v，输出 %q", err, buf.String())
	}
	timestamp, ok := record["time"].(string)
	if !ok || !strings.HasSuffix(timestamp, "Z") {
		t.Fatalf("时间戳 = %v，期望 UTC 的 RFC3339", record["time"])
	}
	if record["level"] != "INFO" {
		t.Fatalf("级别 = %v，期望 INFO", record["level"])
	}
	if record["component"] != "gateway" {
		t.Fatalf("组件字段 = %v，期望 gateway", record["component"])
	}
}

func TestParseLevel(t *testing.T) {
	t.Parallel()

	cases := []struct {
		name  string
		value string
		want  slog.Level
	}{
		{"debug", "debug", slog.LevelDebug},
		{"info", "info", slog.LevelInfo},
		{"warn", "warn", slog.LevelWarn},
		{"error", "ERROR", slog.LevelError},
	}
	for _, c := range cases {
		t.Run(c.name, func(t *testing.T) {
			t.Parallel()
			level, err := logging.ParseLevel(c.value)
			if err != nil {
				t.Fatalf("ParseLevel(%q) 返回错误：%v", c.value, err)
			}
			if level != c.want {
				t.Fatalf("ParseLevel(%q) = %v，期望 %v", c.value, level, c.want)
			}
		})
	}

	for _, invalid := range []string{"", "verbose", "info+1"} {
		if _, err := logging.ParseLevel(invalid); err == nil {
			t.Fatalf("ParseLevel(%q) 未返回错误", invalid)
		}
	}
}

func TestCategoriesCoverFixedVocabulary(t *testing.T) {
	t.Parallel()

	got := []string{
		string(logging.CategoryConfig),
		string(logging.CategoryStartup),
		string(logging.CategoryComponent),
		string(logging.CategoryPanic),
		string(logging.CategoryTransport),
	}
	want := []string{"config", "startup", "component", "panic", "transport"}
	if !slices.Equal(got, want) {
		t.Fatalf("错误类别 = %v，期望 %v", got, want)
	}
}
