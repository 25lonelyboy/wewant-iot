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
	"wewant-iot/gateway/internal/admin"
	"wewant-iot/gateway/internal/platform/buildinfo"
	"wewant-iot/gateway/internal/platform/config"
	"wewant-iot/gateway/internal/platform/logging"
	"wewant-iot/gateway/internal/port"
	"wewant-iot/gateway/internal/supervisor"
)

const (
	componentProcess = "gateway"
	componentAdmin   = "admin"
)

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

	adminServer, err := startAdmin(cfg.Admin, sup, build)
	if err != nil {
		logger.Error("admin 面启动失败",
			"component", componentProcess,
			"category", logging.CategoryStartup,
			"error", err,
		)
		return 1
	}

	code := serve(ctx, logger, sup.Run, adminServer)
	if code == 0 {
		logger.Info("网关已退出", "component", componentProcess)
	}
	return code
}

func startAdmin(cfg config.Admin, source admin.Source, build buildinfo.Info) (*admin.Server, error) {
	if cfg.Listen == "" {
		return nil, nil
	}
	return admin.New(admin.Config{Listen: cfg.Listen, Pprof: cfg.Pprof}, source, build)
}

// serve 并行运行运行时与 admin 面：ctx 取消后两者限时收尾；任一异常退出都
// 映射为退出码 1。
func serve(
	ctx context.Context,
	logger *slog.Logger,
	run func(context.Context) error,
	adminServer *admin.Server,
) int {
	runCtx, cancel := context.WithCancel(ctx)
	defer cancel()

	runDone := make(chan error, 1)
	go func() { runDone <- run(runCtx) }()

	adminDone := make(chan error, 1)
	if adminServer == nil {
		adminDone = nil
	} else {
		go func() { adminDone <- adminServer.Run(runCtx) }()
	}

	exit := 0
	select {
	case err := <-runDone:
		if err != nil {
			exit = 1
		}
		cancel()
		if adminDone != nil {
			if err := <-adminDone; err != nil {
				logger.Error("admin 面异常退出",
					"component", componentAdmin,
					"category", logging.CategoryComponent,
					"error", err,
				)
				exit = 1
			}
		}
	case err := <-adminDone:
		if err != nil {
			logger.Error("admin 面异常退出",
				"component", componentAdmin,
				"category", logging.CategoryComponent,
				"error", err,
			)
			exit = 1
		}
		cancel()
		if err := <-runDone; err != nil {
			exit = 1
		}
	}
	return exit
}

func reportConfigError(logger *slog.Logger, err error) int {
	logger.Error("配置加载失败",
		"component", componentProcess,
		"category", logging.CategoryConfig,
		"error", err,
	)
	return 1
}
