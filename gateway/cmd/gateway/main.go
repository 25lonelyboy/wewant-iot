// Command gateway 是网关进程入口：加载配置、按编译期显式清单装配，并运行
// 到停机信号（ADR-0023）。
package main

import (
	"context"
	"errors"
	"flag"
	"log/slog"
	"os"
	"os/signal"
	"syscall"
	"wewant-iot/gateway/internal/platform/buildinfo"
	"wewant-iot/gateway/internal/platform/config"
	"wewant-iot/gateway/internal/platform/logging"
	"wewant-iot/gateway/internal/port"
	"wewant-iot/gateway/internal/supervisor"
)

const componentProcess = "gateway"

func main() {
	os.Exit(run(os.Args[1:]))
}

func run(args []string) int {
	flags := flag.NewFlagSet(componentProcess, flag.ContinueOnError)
	configPath := flags.String("config", "", "配置文件路径（JSON）")
	if err := flags.Parse(args); err != nil {
		if errors.Is(err, flag.ErrHelp) {
			return 0
		}
		return 2
	}

	ctx, stop := signal.NotifyContext(context.Background(), syscall.SIGTERM, os.Interrupt)
	defer stop()

	fallback := logging.New(os.Stdout, slog.LevelInfo)
	cfg, err := config.Load(*configPath)
	if err != nil {
		return reportConfigError(fallback, err)
	}
	logger := logging.New(os.Stdout, cfg.Level())

	build := buildinfo.Current()
	logger.Info("网关启动",
		"component", componentProcess,
		"version", build.Version,
		"commit", build.Commit,
		"go", build.GoVersion,
		"log_level", cfg.Log.Level,
		"admin_listen", cfg.Admin.Listen,
		"admin_pprof", cfg.Admin.Pprof,
	)

	// 编译期显式清单：本期为空，新增南向适配器或北向传输在此登记。
	adapters := []port.Adapter{}
	transports := []port.Transport{}
	sup := supervisor.New(logger, adapters, transports)

	if err := sup.Run(ctx); err != nil {
		// 停机超时等错误已由监督边界记录一次，这里只决定退出码。
		return 1
	}
	logger.Info("网关已退出", "component", componentProcess)
	return 0
}

func reportConfigError(logger *slog.Logger, err error) int {
	logger.Error("配置加载失败",
		"component", componentProcess,
		"category", logging.CategoryConfig,
		"error", err,
	)
	return 1
}
