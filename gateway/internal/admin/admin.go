// Package admin 提供网关的回环可观测面：健康快照、Prometheus 指标与可配置
// 的 pprof 取证端点（ADR-0023）。
package admin

import (
	"context"
	"errors"
	"fmt"
	"net"
	"net/http"
	"time"
	"wewant-iot/gateway/internal/pipeline"
	"wewant-iot/gateway/internal/platform/buildinfo"
	"wewant-iot/gateway/internal/supervisor"

	"github.com/prometheus/client_golang/prometheus/promhttp"
)

const (
	readHeaderTimeout = 5 * time.Second
	idleTimeout       = 60 * time.Second
	shutdownTimeout   = 5 * time.Second
)

// Config 是 admin 面的监听配置。
type Config struct {
	// Listen 是监听地址，只接受回环主机。
	Listen string
	// Pprof 控制是否暴露 /debug/pprof。
	Pprof bool
}

// Source 是健康与计数快照的来源，由运行时监督提供。
type Source interface {
	Health() supervisor.Health
	Counters() pipeline.Counters
}

// Server 是绑定在回环地址上的 admin HTTP 面。
type Server struct {
	listener net.Listener
	server   *http.Server
}

// New 校验回环地址并立即完成监听；返回后端口已就绪，绑定失败是启动期错误。
func New(cfg Config, source Source, build buildinfo.Info) (*Server, error) {
	if err := requireLoopback(cfg.Listen); err != nil {
		return nil, err
	}
	listener, err := new(net.ListenConfig).Listen(context.Background(), "tcp", cfg.Listen)
	if err != nil {
		return nil, fmt.Errorf("监听 admin 面 %q：%w", cfg.Listen, err)
	}
	// 配置层已校验回环；这里核对实际监听地址，防止解析差异把 admin 面暴露到非回环。
	address, ok := listener.Addr().(*net.TCPAddr)
	if !ok || address.IP == nil || !address.IP.IsLoopback() {
		_ = listener.Close()
		return nil, fmt.Errorf("admin 面实际监听地址 %q 不是回环", listener.Addr())
	}

	registry := newRegistry(source, build)
	mux := http.NewServeMux()
	mux.Handle("GET /healthz", healthHandler(source))
	mux.Handle("GET /metrics", promhttp.HandlerFor(registry, promhttp.HandlerOpts{}))
	if cfg.Pprof {
		registerPprof(mux)
	}

	return &Server{
		listener: listener,
		server: &http.Server{
			Handler:           mux,
			ReadHeaderTimeout: readHeaderTimeout,
			IdleTimeout:       idleTimeout,
		},
	}, nil
}

// Addr 返回实际监听地址；监听端口为 0 时可据此得到分配到的端口。
func (s *Server) Addr() string {
	return s.listener.Addr().String()
}

// Run 提供 admin 面直到 ctx 取消，然后限时优雅关闭。
func (s *Server) Run(ctx context.Context) error {
	served := make(chan error, 1)
	go func() { served <- s.server.Serve(s.listener) }()

	select {
	case <-ctx.Done():
		// 关闭不能继承已取消的 ctx，否则 Shutdown 会立即放弃排空。
		shutdownCtx, cancel := context.WithTimeout(context.WithoutCancel(ctx), shutdownTimeout)
		defer cancel()
		if err := s.server.Shutdown(shutdownCtx); err != nil {
			return fmt.Errorf("关闭 admin 面：%w", err)
		}
		if err := <-served; err != nil && !errors.Is(err, http.ErrServerClosed) {
			return fmt.Errorf("admin 面退出：%w", err)
		}
		return nil
	case err := <-served:
		if errors.Is(err, http.ErrServerClosed) {
			return nil
		}
		return fmt.Errorf("admin 面服务失败：%w", err)
	}
}

func requireLoopback(addr string) error {
	host, _, err := net.SplitHostPort(addr)
	if err != nil {
		return fmt.Errorf("admin 监听地址 %q 非法：%w", addr, err)
	}
	if host == "localhost" {
		return nil
	}
	ip := net.ParseIP(host)
	if ip == nil || !ip.IsLoopback() {
		return fmt.Errorf("admin 监听地址 %q 不是回环", addr)
	}
	return nil
}
