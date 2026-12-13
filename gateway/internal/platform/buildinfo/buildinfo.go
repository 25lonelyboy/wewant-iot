// Package buildinfo 提供构建时注入、供启动日志与指标复用的构建标识。
package buildinfo

import "runtime"

var (
	// version 与 commit 由构建时的 -X 链接参数注入。
	version = "dev"
	commit  = "unknown"
)

// Info 是启动日志与指标消费的构建标识。
type Info struct {
	Version   string
	Commit    string
	GoVersion string
}

// Current 返回当前二进制的构建标识。
func Current() Info {
	return Info{Version: version, Commit: commit, GoVersion: runtime.Version()}
}
