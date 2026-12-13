// Package config 加载网关本地 JSON 配置，并按环境变量覆盖叶子。
//
// 启动时拒绝未知键与非法取值；键与默认值以本包和样例配置为事实源
// （ADR-0023）。
package config

import (
	"bytes"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"log/slog"
	"net"
	"os"
	"strconv"
	"wewant-iot/gateway/internal/platform/logging"
)

// 环境变量按叶子覆盖配置，变量名由键路径大写、点号替换为下划线得到。
const (
	envLogLevel    = "WEWANT_GATEWAY_LOG_LEVEL"
	envAdminListen = "WEWANT_GATEWAY_ADMIN_LISTEN"
	envAdminPprof  = "WEWANT_GATEWAY_ADMIN_PPROF"
)

// Config 是网关启动配置。
type Config struct {
	Log   Log   `json:"log"`
	Admin Admin `json:"admin"`

	level slog.Level
}

// Level 返回 Load 校验后的日志级别；零值配置按 info 处理。
func (c Config) Level() slog.Level {
	return c.level
}

// Log 是日志配置。
type Log struct {
	// Level 是日志级别名：debug、info、warn、error，大小写不敏感。
	Level string `json:"level"`
}

// Admin 是 admin 面配置。
type Admin struct {
	// Listen 是 admin 监听地址，只允许回环主机；空值关闭 admin 面。
	Listen string `json:"listen"`
	// Pprof 控制 admin 面是否暴露 /debug/pprof。
	Pprof bool `json:"pprof"`
}

func defaults() Config {
	return Config{
		Log:   Log{Level: "info"},
		Admin: Admin{Pprof: true},
	}
}

// Load 读取 path 指向的 JSON 配置，应用环境变量覆盖并校验取值。
func Load(path string) (Config, error) {
	if path == "" {
		return Config{}, errors.New("必须通过 -config 指定配置文件")
	}
	data, err := os.ReadFile(path) // #nosec G304 -- 配置路径由运维通过命令行给出
	if err != nil {
		return Config{}, fmt.Errorf("读取配置文件：%w", err)
	}
	if trimmed := bytes.TrimSpace(data); len(trimmed) == 0 || trimmed[0] != '{' {
		return Config{}, errors.New("解析配置文件：根必须是 JSON 对象")
	}

	cfg := defaults()
	decoder := json.NewDecoder(bytes.NewReader(data))
	decoder.DisallowUnknownFields()
	if err := decoder.Decode(&cfg); err != nil {
		return Config{}, fmt.Errorf("解析配置文件：%w", err)
	}
	var extra struct{}
	if err := decoder.Decode(&extra); !errors.Is(err, io.EOF) {
		return Config{}, errors.New("解析配置文件：JSON 之后存在多余内容")
	}
	if err := applyEnvironment(&cfg); err != nil {
		return Config{}, err
	}
	level, err := validate(cfg)
	if err != nil {
		return Config{}, err
	}
	cfg.level = level
	return cfg, nil
}

func applyEnvironment(cfg *Config) error {
	if value, ok := os.LookupEnv(envLogLevel); ok {
		cfg.Log.Level = value
	}
	if value, ok := os.LookupEnv(envAdminListen); ok {
		cfg.Admin.Listen = value
	}
	if value, ok := os.LookupEnv(envAdminPprof); ok {
		pprof, err := strconv.ParseBool(value)
		if err != nil {
			return fmt.Errorf("环境变量 %s 非法：%q", envAdminPprof, value)
		}
		cfg.Admin.Pprof = pprof
	}
	return nil
}

func validate(cfg Config) (slog.Level, error) {
	level, err := logging.ParseLevel(cfg.Log.Level)
	if err != nil {
		return 0, fmt.Errorf("log.level 非法：%w", err)
	}
	if cfg.Admin.Listen == "" {
		return level, nil
	}
	return level, validateListen(cfg.Admin.Listen)
}

func validateListen(addr string) error {
	host, port, err := net.SplitHostPort(addr)
	if err != nil {
		return fmt.Errorf("admin.listen 非法：%w", err)
	}
	if host == "" {
		return errors.New("admin.listen 非法：必须指定回环主机")
	}
	if host != "localhost" {
		ip := net.ParseIP(host)
		if ip == nil || !ip.IsLoopback() {
			return fmt.Errorf("admin.listen 非法：主机 %q 不是回环地址", host)
		}
	}
	number, err := strconv.Atoi(port)
	if err != nil || number < 0 || number > 65535 {
		return fmt.Errorf("admin.listen 非法：端口 %q 超出范围", port)
	}
	return nil
}
