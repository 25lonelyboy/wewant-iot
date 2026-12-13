// Package pipeline 实现本期直转发的数据通路：批次按序交给每个北向传输。
//
// 无本地缓冲、重试与幂等键；硬不变量是任何批次要么送达、要么以错误返回
// 并计数，不允许静默丢弃（ADR-0023）。
package pipeline

import (
	"context"
	"errors"
	"fmt"
	"log/slog"
	"runtime/debug"
	"sync"
	"sync/atomic"
	"wewant-iot/gateway/internal/model"
	"wewant-iot/gateway/internal/platform/logging"
	"wewant-iot/gateway/internal/port"
)

// ErrNoTransport 表示装配中没有北向传输，批次无处投递。
var ErrNoTransport = errors.New("未配置北向传输")

// Counters 是数据通路的累计计数，供健康快照与指标消费。
type Counters struct {
	// ReceivedPoints 是核心接收到的点位总数。
	ReceivedPoints uint64
	// DeliveredPoints 是按传输累计的送达点位数，单个批次送达两个传输计两次。
	DeliveredPoints uint64
	// DeliveryErrors 是投递失败次数，按传输与批次计。
	DeliveryErrors uint64
}

// Pipeline 把适配器产出的批次串行交给每个传输。
//
// Send 不会被并发调用；慢传输对发射方形成背压。同一适配器的批次顺序
// 得到保持，多个适配器之间按到达顺序交错。
type Pipeline struct {
	logger     *slog.Logger
	transports []port.Transport

	mu              sync.Mutex
	receivedPoints  atomic.Uint64
	deliveredPoints atomic.Uint64
	deliveryErrors  atomic.Uint64
}

// New 以固定顺序的传输构造数据通路。
func New(logger *slog.Logger, transports []port.Transport) *Pipeline {
	return &Pipeline{logger: logger, transports: transports}
}

// Emit 把批次按顺序交给每个传输，返回全部投递错误。
func (p *Pipeline) Emit(ctx context.Context, batch model.Batch) error {
	p.receivedPoints.Add(uint64(len(batch)))
	if len(p.transports) == 0 {
		p.deliveryErrors.Add(1)
		return fmt.Errorf("%w：批次含 %d 个点位", ErrNoTransport, len(batch))
	}

	p.mu.Lock()
	defer p.mu.Unlock()

	var errs []error
	for _, transport := range p.transports {
		if err := p.send(ctx, transport, batch); err != nil {
			p.deliveryErrors.Add(1)
			errs = append(errs, fmt.Errorf("传输 %q：%w", transport.Descriptor().Name, err))
			continue
		}
		p.deliveredPoints.Add(uint64(len(batch)))
	}
	return errors.Join(errs...)
}

// Counters 返回当前累计计数。
func (p *Pipeline) Counters() Counters {
	return Counters{
		ReceivedPoints:  p.receivedPoints.Load(),
		DeliveredPoints: p.deliveredPoints.Load(),
		DeliveryErrors:  p.deliveryErrors.Load(),
	}
}

// send 在传输边界恢复 panic，把崩溃转成投递错误而不是杀死进程。
func (p *Pipeline) send(ctx context.Context, transport port.Transport, batch model.Batch) (err error) {
	desc := transport.Descriptor()
	defer func() {
		if recovered := recover(); recovered != nil {
			p.logger.Error("北向传输 panic",
				"component", desc.Name,
				"version", desc.Version,
				"category", logging.CategoryPanic,
				"panic", recovered,
				"stack", string(debug.Stack()),
			)
			err = fmt.Errorf("传输 %q panic：%v", desc.Name, recovered)
		}
	}()
	return transport.Send(ctx, batch)
}
