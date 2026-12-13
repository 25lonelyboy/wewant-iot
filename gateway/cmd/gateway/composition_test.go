package main_test

import (
	"context"
	"errors"
	"io"
	"log/slog"
	"net/http"
	"strings"
	"sync"
	"testing"
	"time"
	"wewant-iot/gateway/internal/admin"
	"wewant-iot/gateway/internal/model"
	"wewant-iot/gateway/internal/platform/buildinfo"
	"wewant-iot/gateway/internal/port"
	"wewant-iot/gateway/internal/supervisor"
	"wewant-iot/gateway/internal/testkit"
)

// 进程内组合缝：真实监督、真实 admin 与假适配器/假传输，验证投递错误可见、
// 组件退避反映到健康端点。
func TestCompositionReportsDeliveryErrorsAndBackoff(t *testing.T) {
	logger := slog.New(slog.NewTextHandler(io.Discard, nil))

	unreachable := errors.New("北向不可达")
	transport := &testkit.FakeTransport{
		Desc: testkit.Descriptor("sink"),
		SendFunc: func(context.Context, model.Batch) error {
			return unreachable
		},
	}
	var once sync.Once
	emitter := &testkit.FakeAdapter{
		Desc: testkit.Descriptor("emitter"),
		RunFunc: func(ctx context.Context, emit port.Emit) error {
			once.Do(func() { _ = emit(ctx, testkit.BatchOf("a")) })
			<-ctx.Done()
			return nil
		},
	}
	flaky := &testkit.FakeAdapter{
		Desc: testkit.Descriptor("flaky"),
		RunFunc: func(context.Context, port.Emit) error {
			return errors.New("采集失败")
		},
	}

	sup := supervisor.New(logger, []port.Adapter{emitter, flaky}, []port.Transport{transport})
	server, err := admin.New(admin.Config{Listen: "127.0.0.1:0"}, sup, buildinfo.Current())
	if err != nil {
		t.Fatalf("创建 admin 面失败：%v", err)
	}
	base := "http://" + server.Addr()

	ctx, cancel := context.WithCancel(context.Background())
	runDone := make(chan error, 1)
	adminDone := make(chan error, 1)
	go func() { runDone <- sup.Run(ctx) }()
	go func() { adminDone <- server.Run(ctx) }()
	t.Cleanup(func() {
		cancel()
		for name, done := range map[string]chan error{"运行时": runDone, "admin 面": adminDone} {
			select {
			case err := <-done:
				if err != nil {
					t.Errorf("%s退出错误：%v", name, err)
				}
			case <-time.After(5 * time.Second):
				t.Errorf("%s未在限时内退出", name)
			}
		}
	})

	waitForStatus(t, base+"/healthz", http.StatusServiceUnavailable)

	status, metrics := get(t, base+"/metrics")
	if status != http.StatusOK {
		t.Fatalf("指标状态码 = %d，期望 200：%s", status, metrics)
	}
	for _, line := range []string{
		"wewant_gateway_points_received_total 1",
		"wewant_gateway_delivery_errors_total 1",
		`wewant_gateway_component_up{component="emitter",version="test"} 1`,
		`wewant_gateway_component_restarts_total{component="flaky",version="test"}`,
	} {
		if !strings.Contains(metrics, line) {
			t.Fatalf("指标缺失 %q：\n%s", line, metrics)
		}
	}
}

func waitForStatus(t *testing.T, url string, want int) string {
	t.Helper()

	deadline := time.Now().Add(10 * time.Second)
	for time.Now().Before(deadline) {
		ctx, cancel := context.WithTimeout(context.Background(), time.Second)
		request, err := http.NewRequestWithContext(ctx, http.MethodGet, url, nil)
		if err != nil {
			cancel()
			t.Fatalf("构造请求失败：%v", err)
		}
		response, err := http.DefaultClient.Do(request)
		if err == nil {
			body, readErr := io.ReadAll(response.Body)
			_ = response.Body.Close()
			cancel()
			if readErr != nil {
				t.Fatalf("读取响应失败：%v", readErr)
			}
			if response.StatusCode == want {
				return string(body)
			}
		} else {
			cancel()
		}
		time.Sleep(50 * time.Millisecond)
	}
	t.Fatalf("等待 %s 返回 %d 超时", url, want)
	return ""
}
