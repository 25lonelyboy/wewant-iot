package pipeline

import (
	"bytes"
	"context"
	"errors"
	"io"
	"log/slog"
	"strings"
	"testing"
	"wewant-iot/gateway/internal/model"
	"wewant-iot/gateway/internal/port"
	"wewant-iot/gateway/internal/testkit"
)

func testLogger() *slog.Logger {
	return slog.New(slog.NewJSONHandler(io.Discard, nil))
}

func recordingTransport(name string, calls *[]string) *testkit.FakeTransport {
	return &testkit.FakeTransport{
		Desc: testkit.Descriptor(name),
		SendFunc: func(_ context.Context, batch model.Batch) error {
			*calls = append(*calls, name+":"+batch[0].PointID)
			return nil
		},
	}
}

func TestEmitDeliversBatchesToTransportsInOrder(t *testing.T) {
	t.Parallel()

	var calls []string
	p := New(testLogger(), []port.Transport{
		recordingTransport("t1", &calls),
		recordingTransport("t2", &calls),
	})

	if err := p.Emit(context.Background(), testkit.BatchOf("a")); err != nil {
		t.Fatalf("Emit(a) 返回错误：%v", err)
	}
	if err := p.Emit(context.Background(), testkit.BatchOf("b")); err != nil {
		t.Fatalf("Emit(b) 返回错误：%v", err)
	}

	want := []string{"t1:a", "t2:a", "t1:b", "t2:b"}
	if strings.Join(calls, ",") != strings.Join(want, ",") {
		t.Fatalf("送达顺序 = %v，期望 %v", calls, want)
	}

	counters := p.Counters()
	if counters.ReceivedPoints != 2 {
		t.Fatalf("接收点位数 = %d，期望 2", counters.ReceivedPoints)
	}
	if counters.DeliveredPoints != 4 {
		t.Fatalf("送达点位数 = %d，期望 4（两个传输各两批）", counters.DeliveredPoints)
	}
	if counters.DeliveryErrors != 0 {
		t.Fatalf("投递错误数 = %d，期望 0", counters.DeliveryErrors)
	}
}

func TestEmitReturnsDeliveryErrorAndCountsIt(t *testing.T) {
	t.Parallel()

	deliveryErr := errors.New("连接被拒绝")
	var calls []string
	p := New(testLogger(), []port.Transport{
		recordingTransport("ok", &calls),
		&testkit.FakeTransport{
			Desc: testkit.Descriptor("broken"),
			SendFunc: func(context.Context, model.Batch) error {
				return deliveryErr
			},
		},
	})

	err := p.Emit(context.Background(), testkit.BatchOf("a"))
	if !errors.Is(err, deliveryErr) {
		t.Fatalf("Emit 返回错误 = %v，期望包含投递错误", err)
	}
	if !strings.Contains(err.Error(), "broken") {
		t.Fatalf("错误 %q 未指明失败的传输", err)
	}

	counters := p.Counters()
	if counters.DeliveryErrors != 1 {
		t.Fatalf("投递错误数 = %d，期望 1", counters.DeliveryErrors)
	}
	if counters.ReceivedPoints != 1 {
		t.Fatalf("接收点位数 = %d，期望 1", counters.ReceivedPoints)
	}
	if counters.DeliveredPoints != 1 {
		t.Fatalf("送达点位数 = %d，期望 1（健康传输仍收到批次）", counters.DeliveredPoints)
	}
}

func TestEmitWithoutTransportsReportsError(t *testing.T) {
	t.Parallel()

	p := New(testLogger(), nil)

	if err := p.Emit(context.Background(), testkit.BatchOf("a")); !errors.Is(err, ErrNoTransport) {
		t.Fatalf("Emit 返回错误 = %v，期望 %v", err, ErrNoTransport)
	}
	if counters := p.Counters(); counters.DeliveryErrors != 1 {
		t.Fatalf("投递错误数 = %d，期望 1（不允许静默丢弃）", counters.DeliveryErrors)
	}
}

func TestEmitRecoversTransportPanicAsDeliveryError(t *testing.T) {
	t.Parallel()

	var logs bytes.Buffer
	p := New(slog.New(slog.NewJSONHandler(&logs, nil)), []port.Transport{
		&testkit.FakeTransport{
			Desc: testkit.Descriptor("panicky"),
			SendFunc: func(context.Context, model.Batch) error {
				panic("传输内部崩溃")
			},
		},
	})

	err := p.Emit(context.Background(), testkit.BatchOf("a"))
	if err == nil || !strings.Contains(err.Error(), "panic") {
		t.Fatalf("Emit 返回错误 = %v，期望包含 panic", err)
	}
	if counters := p.Counters(); counters.DeliveryErrors != 1 {
		t.Fatalf("投递错误数 = %d，期望 1", counters.DeliveryErrors)
	}
	if !strings.Contains(logs.String(), `"category":"panic"`) {
		t.Fatalf("panic 日志未携带 panic 类别：%s", logs.String())
	}
}
