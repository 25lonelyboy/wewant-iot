// Package logging 构造网关的结构化日志器，并定义边界错误的固定类别。
//
// 日志为 JSON、UTC 时间戳并输出到调用方给定的流；错误类别见 Category
// （ADR-0023）。
package logging

import (
	"fmt"
	"io"
	"log/slog"
	"strings"
	"time"
)

// Category 是边界错误记录携带的固定类别。
type Category string

const (
	// CategoryConfig 表示配置加载或校验失败。
	CategoryConfig Category = "config"
	// CategoryStartup 表示进程装配或启动失败。
	CategoryStartup Category = "startup"
	// CategoryComponent 表示适配器运行失败与监督重启。
	CategoryComponent Category = "component"
	// CategoryPanic 表示组件边界恢复的 panic。
	CategoryPanic Category = "panic"
	// CategoryTransport 表示北向传输投递失败。
	CategoryTransport Category = "transport"
)

// ParseLevel 把配置中的级别名解析为 slog 级别，只接受 debug、info、
// warn、error 四个标准名，大小写不敏感。
func ParseLevel(name string) (slog.Level, error) {
	switch strings.ToLower(name) {
	case "debug":
		return slog.LevelDebug, nil
	case "info":
		return slog.LevelInfo, nil
	case "warn":
		return slog.LevelWarn, nil
	case "error":
		return slog.LevelError, nil
	default:
		return 0, fmt.Errorf("未知日志级别 %q", name)
	}
}

// New 构造输出 JSON 的日志器，时间戳统一为 UTC。
func New(w io.Writer, level slog.Level) *slog.Logger {
	opts := &slog.HandlerOptions{
		Level: level,
		ReplaceAttr: func(groups []string, attr slog.Attr) slog.Attr {
			if len(groups) == 0 && attr.Key == slog.TimeKey {
				if timestamp, ok := attr.Value.Any().(time.Time); ok {
					return slog.String(slog.TimeKey, timestamp.UTC().Format(time.RFC3339Nano))
				}
			}
			return attr
		},
	}
	return slog.New(slog.NewJSONHandler(w, opts))
}
