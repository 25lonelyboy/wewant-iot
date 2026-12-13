package buildinfo

import "testing"

func TestCurrentProvidesIdentity(t *testing.T) {
	t.Parallel()

	info := Current()
	if info.Version == "" {
		t.Fatal("version must not be empty")
	}
	if info.Commit == "" {
		t.Fatal("commit must not be empty")
	}
}
