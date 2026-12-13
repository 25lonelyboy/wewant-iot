package admin

import (
	"net/http"
	"net/http/pprof" // #nosec G108 -- admin 面只绑回环，pprof 是 ADR-0023 的可观测契约
)

// registerPprof 把标准库 pprof 处理器挂到显式 mux，不触碰 DefaultServeMux。
func registerPprof(mux *http.ServeMux) {
	mux.HandleFunc("GET /debug/pprof/", pprof.Index)
	mux.HandleFunc("GET /debug/pprof/cmdline", pprof.Cmdline)
	mux.HandleFunc("GET /debug/pprof/profile", pprof.Profile)
	mux.HandleFunc("GET /debug/pprof/symbol", pprof.Symbol)
	mux.HandleFunc("GET /debug/pprof/trace", pprof.Trace)
}
