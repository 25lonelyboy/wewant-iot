package buildinfo

import "testing"

func TestCurrentProvidesIdentity(t *testing.T) {
	t.Parallel()

	info := Current()
	if info.Version == "" {
		t.Fatal("版本不能为空")
	}
	if info.Commit == "" {
		t.Fatal("提交不能为空")
	}
	if info.GoVersion == "" {
		t.Fatal("Go 版本不能为空")
	}
}
