// Package buildinfo exposes the identity stamped into the gateway binary at link time.
package buildinfo

var (
	version = "dev"
	commit  = "unknown"
)

// Info is the build identity consumed by startup logs and metrics.
type Info struct {
	Version string
	Commit  string
}

// Current returns the build identity of the running binary.
func Current() Info {
	return Info{Version: version, Commit: commit}
}
