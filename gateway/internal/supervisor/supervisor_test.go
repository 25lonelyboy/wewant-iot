package supervisor

import (
	"bytes"
	"context"
	"errors"
	"log/slog"
	"strings"
	"sync"
	"sync/atomic"
	"testing"
	"time"
	"wewant-iot/gateway/internal/model"
	"wewant-iot/gateway/internal/port"
	"wewant-iot/gateway/internal/testkit"
)

func testOptions() options {
	return options{
		stopTimeout: 100 * time.Millisecond,
		backoffBase: time.Millisecond,
		backoffMax:  5 * time.Millisecond,
	}
}

func testLogger() (*slog.Logger, *bytes.Buffer) {
	var buf bytes.Buffer
	return slog.New(slog.NewJSONHandler(&buf, nil)), &buf
}

func waitFor(t *testing.T, timeout time.Duration, condition func() bool) {
	t.Helper()
	deadline := time.Now().Add(timeout)
	for time.Now().Before(deadline) {
		if condition() {
			return
		}
		time.Sleep(time.Millisecond)
	}
	t.Fatal("等待条件超时")
}

func TestRunStopsCleanlyWithEmptyAssembly(t *testing.T) {
	t.Parallel()

	logger, _ := testLogger()
	sup := newSupervisor(logger, nil, nil, testOptions())
	ctx, cancel := context.WithCancel(context.Background())

	done := make(chan error, 1)
	go func() { done <- sup.Run(ctx) }()
	cancel()

	select {
	case err := <-done:
		if err != nil {
			t.Fatalf("空装配退出错误 = %v，期望 nil", err)
		}
	case <-time.After(time.Second):
		t.Fatal("空装配在取消后未限时返回")
	}
	if components := sup.Health().Components; len(components) != 0 {
		t.Fatalf("健康快照组件数 = %d，期望 0", len(components))
	}
}

func TestBatchesReachTransportInOrder(t *testing.T) {
	t.Parallel()

	logger, _ := testLogger()
	var (
		mu        sync.Mutex
		delivered []string
	)
	adapter := &testkit.FakeAdapter{
		Desc: testkit.Descriptor("sim"),
		RunFunc: func(ctx context.Context, emit port.Emit) error {
			for _, id := range []string{"x", "y", "z"} {
				if err := emit(ctx, testkit.BatchOf(id)); err != nil {
					return err
				}
			}
			<-ctx.Done()
			return nil
		},
	}
	transport := &testkit.FakeTransport{
		Desc: testkit.Descriptor("sink"),
		SendFunc: func(_ context.Context, batch model.Batch) error {
			mu.Lock()
			defer mu.Unlock()
			delivered = append(delivered, batch[0].PointID)
			return nil
		},
	}

	sup := newSupervisor(logger, []port.Adapter{adapter}, []port.Transport{transport}, testOptions())
	ctx, cancel := context.WithCancel(context.Background())
	done := make(chan error, 1)
	go func() { done <- sup.Run(ctx) }()

	waitFor(t, time.Second, func() bool {
		mu.Lock()
		defer mu.Unlock()
		return len(delivered) == 3
	})
	cancel()
	if err := <-done; err != nil {
		t.Fatalf("取消后退出错误 = %v，期望 nil", err)
	}

	mu.Lock()
	order := strings.Join(delivered, ",")
	mu.Unlock()
	if order != "x,y,z" {
		t.Fatalf("送达顺序 = %v，期望 x,y,z", order)
	}
	components := sup.Health().Components
	if len(components) != 1 || components[0].Name != "sim" || components[0].Version != "test" {
		t.Fatalf("健康快照 = %+v，期望单个组件 sim/test", components)
	}
}

func TestAdapterErrorRestartsAndShowsInHealth(t *testing.T) {
	t.Parallel()

	logger, logs := testLogger()
	boom := errors.New("采集失败")
	var runs atomic.Uint64
	adapter := &testkit.FakeAdapter{
		Desc: testkit.Descriptor("flaky"),
		RunFunc: func(ctx context.Context, _ port.Emit) error {
			if runs.Add(1) == 1 {
				return boom
			}
			<-ctx.Done()
			return nil
		},
	}

	sup := newSupervisor(logger, []port.Adapter{adapter}, nil, testOptions())
	ctx, cancel := context.WithCancel(context.Background())
	done := make(chan error, 1)
	go func() { done <- sup.Run(ctx) }()

	waitFor(t, time.Second, func() bool {
		components := sup.Health().Components
		return len(components) == 1 && components[0].Restarts >= 1
	})
	component := sup.Health().Components[0]
	if !strings.Contains(component.LastError, "采集失败") {
		t.Fatalf("最近错误 = %q，期望包含采集失败", component.LastError)
	}
	waitFor(t, time.Second, func() bool { return runs.Load() >= 2 })
	cancel()
	if err := <-done; err != nil {
		t.Fatalf("取消后退出错误 = %v，期望 nil", err)
	}
	if runs.Load() < 2 {
		t.Fatalf("适配器运行次数 = %d，期望至少 2 次（发生重启）", runs.Load())
	}
	if !strings.Contains(logs.String(), `"category":"component"`) {
		t.Fatalf("组件失败日志未携带 component 类别：%s", logs.String())
	}
}

func TestAdapterPanicIsRecoveredAndStackLogged(t *testing.T) {
	t.Parallel()

	logger, logs := testLogger()
	adapter := &testkit.FakeAdapter{
		Desc: testkit.Descriptor("panicky"),
		RunFunc: func(context.Context, port.Emit) error {
			panic("适配器内部崩溃")
		},
	}

	sup := newSupervisor(logger, []port.Adapter{adapter}, nil, testOptions())
	ctx, cancel := context.WithCancel(context.Background())
	done := make(chan error, 1)
	go func() { done <- sup.Run(ctx) }()

	waitFor(t, time.Second, func() bool {
		components := sup.Health().Components
		return len(components) == 1 && components[0].Restarts >= 1 &&
			strings.Contains(components[0].LastError, "panic")
	})
	cancel()
	if err := <-done; err != nil {
		t.Fatalf("panic 后退出错误 = %v，期望 nil（进程保持存活）", err)
	}

	output := logs.String()
	if !strings.Contains(output, `"stack"`) {
		t.Fatalf("日志未记录堆栈：%s", output)
	}
	if !strings.Contains(output, `"category":"panic"`) {
		t.Fatalf("panic 日志未携带 panic 类别：%s", output)
	}
}

func TestDeliveryErrorReachesEmitterAndIsCounted(t *testing.T) {
	t.Parallel()

	logger, _ := testLogger()
	unreachable := errors.New("北向不可达")
	emitted := make(chan error, 1)
	var first atomic.Bool
	adapter := &testkit.FakeAdapter{
		Desc: testkit.Descriptor("emitter"),
		RunFunc: func(ctx context.Context, emit port.Emit) error {
			if first.CompareAndSwap(false, true) {
				err := emit(ctx, testkit.BatchOf("a"))
				emitted <- err
				return err
			}
			<-ctx.Done()
			return nil
		},
	}
	transport := &testkit.FakeTransport{
		Desc: testkit.Descriptor("down"),
		SendFunc: func(context.Context, model.Batch) error {
			return unreachable
		},
	}

	sup := newSupervisor(logger, []port.Adapter{adapter}, []port.Transport{transport}, testOptions())
	ctx, cancel := context.WithCancel(context.Background())
	done := make(chan error, 1)
	go func() { done <- sup.Run(ctx) }()

	select {
	case err := <-emitted:
		if !errors.Is(err, unreachable) {
			t.Fatalf("发射方收到错误 = %v，期望包含投递错误", err)
		}
	case <-time.After(time.Second):
		t.Fatal("投递错误未返回给发射方")
	}
	if counters := sup.Counters(); counters.DeliveryErrors != 1 {
		t.Fatalf("投递错误计数 = %d，期望 1", counters.DeliveryErrors)
	}
	cancel()
	if err := <-done; err != nil {
		t.Fatalf("取消后退出错误 = %v，期望 nil", err)
	}
}

func TestRunReportsStopTimeoutWithUnstoppedComponents(t *testing.T) {
	t.Parallel()

	logger, _ := testLogger()
	release := make(chan struct{})
	started := make(chan struct{})
	adapter := &testkit.FakeAdapter{
		Desc: testkit.Descriptor("stuck"),
		RunFunc: func(context.Context, port.Emit) error {
			close(started)
			<-release
			return nil
		},
	}
	defer close(release)

	sup := newSupervisor(logger, []port.Adapter{adapter}, nil, options{
		stopTimeout: 20 * time.Millisecond,
		backoffBase: time.Millisecond,
		backoffMax:  5 * time.Millisecond,
	})
	ctx, cancel := context.WithCancel(context.Background())
	done := make(chan error, 1)
	go func() { done <- sup.Run(ctx) }()

	<-started
	cancel()

	select {
	case err := <-done:
		if !errors.Is(err, ErrStopTimeout) {
			t.Fatalf("退出错误 = %v，期望 %v", err, ErrStopTimeout)
		}
		if !strings.Contains(err.Error(), "stuck") {
			t.Fatalf("退出错误 %q 未指明未停组件", err)
		}
	case <-time.After(time.Second):
		t.Fatal("停机超时未限时返回")
	}
}

func TestBackoffDelayDoublesFromBaseToCap(t *testing.T) {
	t.Parallel()

	base := 500 * time.Millisecond
	maxDelay := 30 * time.Second
	cases := []struct {
		attempts uint64
		want     time.Duration
	}{
		{1, 500 * time.Millisecond},
		{2, time.Second},
		{3, 2 * time.Second},
		{4, 4 * time.Second},
		{5, 8 * time.Second},
		{6, 16 * time.Second},
		{7, 30 * time.Second},
		{100, 30 * time.Second},
	}
	for _, c := range cases {
		if got := backoffDelay(c.attempts, base, maxDelay); got != c.want {
			t.Fatalf("backoffDelay(%d) = %v，期望 %v", c.attempts, got, c.want)
		}
	}
}
