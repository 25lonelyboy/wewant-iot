package admin_test

import (
	"context"
	"encoding/json"
	"io"
	"net"
	"net/http"
	"net/url"
	"strings"
	"sync"
	"testing"
	"time"
	"wewant-iot/gateway/internal/admin"
	"wewant-iot/gateway/internal/pipeline"
	"wewant-iot/gateway/internal/platform/buildinfo"
	"wewant-iot/gateway/internal/supervisor"
)

type fakeSource struct {
	mu       sync.Mutex
	health   supervisor.Health
	counters pipeline.Counters
}

func (f *fakeSource) Health() supervisor.Health {
	f.mu.Lock()
	defer f.mu.Unlock()
	return f.health
}

func (f *fakeSource) Counters() pipeline.Counters {
	f.mu.Lock()
	defer f.mu.Unlock()
	return f.counters
}

func (f *fakeSource) setCounters(counters pipeline.Counters) {
	f.mu.Lock()
	defer f.mu.Unlock()
	f.counters = counters
}

func startServer(t *testing.T, source admin.Source, pprof bool) string {
	t.Helper()

	server, err := admin.New(
		admin.Config{Listen: "127.0.0.1:0", Pprof: pprof},
		source,
		buildinfo.Info{Version: "v9.8.7", Commit: "deadbeef", GoVersion: "go1.27.5"},
	)
	if err != nil {
		t.Fatalf("创建 admin 面失败：%v", err)
	}
	address := server.Addr()
	ctx, cancel := context.WithCancel(context.Background())
	done := make(chan error, 1)
	go func() { done <- server.Run(ctx) }()
	t.Cleanup(func() {
		cancel()
		select {
		case err := <-done:
			if err != nil {
				t.Errorf("关闭 admin 面失败：%v", err)
			}
		case <-time.After(5 * time.Second):
			t.Error("admin 面未在限时内关闭")
		}
	})
	return "http://" + address
}

func get(t *testing.T, url string) (int, string, http.Header) {
	t.Helper()

	ctx, cancel := context.WithTimeout(context.Background(), 5*time.Second)
	defer cancel()
	request, err := http.NewRequestWithContext(ctx, http.MethodGet, url, nil)
	if err != nil {
		t.Fatalf("构造请求失败：%v", err)
	}
	response, err := http.DefaultClient.Do(request)
	if err != nil {
		t.Fatalf("请求 %s 失败：%v", url, err)
	}
	defer func() { _ = response.Body.Close() }()
	body, err := io.ReadAll(response.Body)
	if err != nil {
		t.Fatalf("读取响应失败：%v", err)
	}
	return response.StatusCode, string(body), response.Header
}

func TestHealthReportsAllRunningAsOK(t *testing.T) {
	t.Parallel()

	source := &fakeSource{health: supervisor.Health{Components: []supervisor.ComponentHealth{{
		Name: "sim", Version: "test", State: supervisor.StateRunning,
	}}}}
	base := startServer(t, source, false)

	status, body, header := get(t, base+"/healthz")
	if status != http.StatusOK {
		t.Fatalf("健康状态码 = %d，期望 200：%s", status, body)
	}
	if header.Get("Content-Type") != "application/json" {
		t.Fatalf("Content-Type = %q，期望 application/json", header.Get("Content-Type"))
	}
	var snapshot struct {
		Status     string `json:"status"`
		Components []struct {
			Name     string `json:"name"`
			Version  string `json:"version"`
			State    string `json:"state"`
			Restarts uint64 `json:"restarts"`
		} `json:"components"`
	}
	if err := json.Unmarshal([]byte(body), &snapshot); err != nil {
		t.Fatalf("健康快照不是合法 JSON：%v：%s", err, body)
	}
	if snapshot.Status != "ok" {
		t.Fatalf("状态 = %q，期望 ok", snapshot.Status)
	}
	if len(snapshot.Components) != 1 || snapshot.Components[0].Name != "sim" ||
		snapshot.Components[0].Version != "test" || snapshot.Components[0].State != "running" {
		t.Fatalf("组件快照 = %+v，期望 sim/test/running", snapshot.Components)
	}
}

func TestHealthReportsBackoffAsUnavailable(t *testing.T) {
	t.Parallel()

	source := &fakeSource{health: supervisor.Health{Components: []supervisor.ComponentHealth{{
		Name:      "flaky",
		Version:   "test",
		State:     supervisor.StateBackoff,
		Restarts:  3,
		LastError: "采集失败",
	}}}}
	base := startServer(t, source, false)

	status, body, _ := get(t, base+"/healthz")
	if status != http.StatusServiceUnavailable {
		t.Fatalf("健康状态码 = %d，期望 503：%s", status, body)
	}
	var snapshot struct {
		Status     string `json:"status"`
		Components []struct {
			Restarts  uint64 `json:"restarts"`
			LastError string `json:"last_error"`
		} `json:"components"`
	}
	if err := json.Unmarshal([]byte(body), &snapshot); err != nil {
		t.Fatalf("健康快照不是合法 JSON：%v：%s", err, body)
	}
	if snapshot.Status != "degraded" {
		t.Fatalf("状态 = %q，期望 degraded", snapshot.Status)
	}
	if len(snapshot.Components) != 1 || snapshot.Components[0].Restarts != 3 ||
		snapshot.Components[0].LastError != "采集失败" {
		t.Fatalf("组件快照 = %+v，期望重启 3 次并带最近错误", snapshot.Components)
	}
}

func TestMetricsExposeContractFamilies(t *testing.T) {
	t.Parallel()

	source := &fakeSource{
		health: supervisor.Health{Components: []supervisor.ComponentHealth{{
			Name: "sim", Version: "test", State: supervisor.StateRunning, Restarts: 4,
		}}},
		counters: pipeline.Counters{ReceivedPoints: 3, DeliveredPoints: 2, DeliveryErrors: 1},
	}
	base := startServer(t, source, false)

	status, body, _ := get(t, base+"/metrics")
	if status != http.StatusOK {
		t.Fatalf("指标状态码 = %d，期望 200：%s", status, body)
	}
	want := []string{
		"wewant_gateway_build_info",
		"wewant_gateway_component_up",
		"wewant_gateway_component_restarts_total",
		"wewant_gateway_points_received_total",
		"wewant_gateway_points_delivered_total",
		"wewant_gateway_delivery_errors_total",
	}
	for _, name := range want {
		if !strings.Contains(body, name) {
			t.Fatalf("指标缺失 %s：\n%s", name, body)
		}
	}
	for _, line := range []string{
		`wewant_gateway_build_info{commit="deadbeef",go_version="go1.27.5",version="v9.8.7"} 1`,
		`wewant_gateway_component_up{component="sim",version="test"} 1`,
		`wewant_gateway_component_restarts_total{component="sim",version="test"} 4`,
		"wewant_gateway_points_received_total 3",
		"wewant_gateway_points_delivered_total 2",
		"wewant_gateway_delivery_errors_total 1",
	} {
		if !strings.Contains(body, line) {
			t.Fatalf("指标行缺失 %q：\n%s", line, body)
		}
	}
}

func TestMetricsFollowRuntimeCounters(t *testing.T) {
	t.Parallel()

	source := &fakeSource{}
	base := startServer(t, source, false)

	_, first, _ := get(t, base+"/metrics")
	if !strings.Contains(first, "wewant_gateway_points_received_total 0") {
		t.Fatalf("初始接收计数缺失：\n%s", first)
	}

	source.setCounters(pipeline.Counters{ReceivedPoints: 7, DeliveredPoints: 5, DeliveryErrors: 2})
	_, second, _ := get(t, base+"/metrics")
	for _, line := range []string{
		"wewant_gateway_points_received_total 7",
		"wewant_gateway_points_delivered_total 5",
		"wewant_gateway_delivery_errors_total 2",
	} {
		if !strings.Contains(second, line) {
			t.Fatalf("计数未随快照递增，缺失 %q：\n%s", line, second)
		}
	}
}

func TestPprofToggle(t *testing.T) {
	t.Parallel()

	t.Run("默认开启", func(t *testing.T) {
		t.Parallel()
		base := startServer(t, &fakeSource{}, true)
		if status, body, _ := get(t, base+"/debug/pprof/"); status != http.StatusOK {
			t.Fatalf("pprof 状态码 = %d，期望 200：%s", status, body)
		}
	})
	t.Run("可配置关闭", func(t *testing.T) {
		t.Parallel()
		base := startServer(t, &fakeSource{}, false)
		if status, body, _ := get(t, base+"/debug/pprof/"); status != http.StatusNotFound {
			t.Fatalf("pprof 状态码 = %d，期望 404：%s", status, body)
		}
	})
}

func TestRejectsNonLoopbackListen(t *testing.T) {
	t.Parallel()

	for _, listen := range []string{"0.0.0.0:0", "192.0.2.10:9090", "127.0.0.1"} {
		_, err := admin.New(admin.Config{Listen: listen}, &fakeSource{}, buildinfo.Info{})
		if err == nil {
			t.Fatalf("非回环或非法地址 %q 未被拒绝", listen)
		}
	}
}

func TestServesOnLoopbackAddress(t *testing.T) {
	t.Parallel()

	base := startServer(t, &fakeSource{}, false)
	parsed, err := url.Parse(base)
	if err != nil {
		t.Fatalf("解析服务地址失败：%v", err)
	}
	ip := net.ParseIP(parsed.Hostname())
	if ip == nil || !ip.IsLoopback() {
		t.Fatalf("监听地址 %q 不是回环", parsed.Host)
	}
}
