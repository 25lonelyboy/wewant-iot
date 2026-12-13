// Package supervisor 是网关运行时与监督内核：按装配清单运行南向适配器，
// 把批次经由数据通路直转给北向传输，并在组件边界恢复 panic、退避重启与
// 暴露健康快照（ADR-0023）。
package supervisor

import (
	"context"
	"errors"
	"fmt"
	"log/slog"
	"runtime/debug"
	"strings"
	"sync"
	"sync/atomic"
	"time"
	"wewant-iot/gateway/internal/pipeline"
	"wewant-iot/gateway/internal/port"
)

const (
	defaultStopTimeout = 10 * time.Second
	defaultBackoffBase = 500 * time.Millisecond
	defaultBackoffMax  = 30 * time.Second
)

// ErrStopTimeout 表示取消上下文后仍有组件未在限时内返回。
var ErrStopTimeout = errors.New("组件停机超时")

// errAdapterExited 表示适配器在上下文取消前自行返回，按组件失败处理。
var errAdapterExited = errors.New("适配器在取消前返回")

// State 是组件在健康快照中的运行状态。
type State string

const (
	// StateRunning 表示组件正在运行。
	StateRunning State = "running"
	// StateBackoff 表示组件失败后处于重启退避。
	StateBackoff State = "backoff"
)

// ComponentHealth 是单个适配器在健康快照中的状态。
type ComponentHealth struct {
	// Name 与 Version 来自组件描述符。
	Name    string
	Version string
	// State 是当前运行状态。
	State State
	// Restarts 是本次进程内累计重启次数。
	Restarts uint64
	// LastError 是最近一次失败的错误文本，未失败时为空。
	LastError string
}

// Health 是全部被监督组件的健康快照。
type Health struct {
	Components []ComponentHealth
}

// Supervisor 装配并运行南向适配器与北向传输。
type Supervisor struct {
	logger      *slog.Logger
	adapters    []port.Adapter
	pipeline    *pipeline.Pipeline
	stopTimeout time.Duration
	backoffBase time.Duration
	backoffMax  time.Duration

	mu         sync.Mutex
	components []componentStatus
}

type componentStatus struct {
	name      string
	version   string
	state     State
	restarts  uint64
	lastError string
}

// options 是运行时行为参数；零值取 ADR 固定的默认值，测试可缩短。
type options struct {
	stopTimeout time.Duration
	backoffBase time.Duration
	backoffMax  time.Duration
}

// New 以默认监督参数装配运行时。
func New(logger *slog.Logger, adapters []port.Adapter, transports []port.Transport) *Supervisor {
	return newSupervisor(logger, adapters, transports, options{})
}

func newSupervisor(
	logger *slog.Logger,
	adapters []port.Adapter,
	transports []port.Transport,
	opts options,
) *Supervisor {
	if opts.stopTimeout <= 0 {
		opts.stopTimeout = defaultStopTimeout
	}
	if opts.backoffBase <= 0 {
		opts.backoffBase = defaultBackoffBase
	}
	if opts.backoffMax <= 0 {
		opts.backoffMax = defaultBackoffMax
	}

	components := make([]componentStatus, len(adapters))
	for i, adapter := range adapters {
		desc := adapter.Descriptor()
		components[i] = componentStatus{name: desc.Name, version: desc.Version, state: StateRunning}
	}

	return &Supervisor{
		logger:      logger,
		adapters:    adapters,
		pipeline:    pipeline.New(logger, transports),
		stopTimeout: opts.stopTimeout,
		backoffBase: opts.backoffBase,
		backoffMax:  opts.backoffMax,
		components:  components,
	}
}

// Run 阻塞运行全部适配器，直到 ctx 取消；取消后限时等待组件返回。
//
// 正常停机返回 nil；超过停机时限时返回包装了 ErrStopTimeout 的错误，并
// 在错误中列出未停组件。组件失败与 panic 由监督循环自行重启，不作为 Run
// 的返回值。
func (s *Supervisor) Run(ctx context.Context) error {
	var wg sync.WaitGroup
	stopped := make([]atomic.Bool, len(s.adapters))
	wg.Add(len(s.adapters))
	for index, adapter := range s.adapters {
		go func() {
			defer wg.Done()
			defer stopped[index].Store(true)
			s.supervise(ctx, index, adapter)
		}()
	}

	<-ctx.Done()

	finished := make(chan struct{})
	go func() {
		wg.Wait()
		close(finished)
	}()

	timer := time.NewTimer(s.stopTimeout)
	defer timer.Stop()
	select {
	case <-finished:
		return nil
	case <-timer.C:
		var stuck []string
		for index, adapter := range s.adapters {
			if !stopped[index].Load() {
				stuck = append(stuck, adapter.Descriptor().Name)
			}
		}
		s.logger.Error("停机超时", "components", stuck)
		return fmt.Errorf("%w：%s", ErrStopTimeout, strings.Join(stuck, ", "))
	}
}

// Health 返回全部组件当前的健康快照，顺序与装配清单一致。
func (s *Supervisor) Health() Health {
	s.mu.Lock()
	defer s.mu.Unlock()

	snapshot := Health{Components: make([]ComponentHealth, len(s.components))}
	for index, component := range s.components {
		snapshot.Components[index] = ComponentHealth{
			Name:      component.name,
			Version:   component.version,
			State:     component.state,
			Restarts:  component.restarts,
			LastError: component.lastError,
		}
	}
	return snapshot
}

// Counters 返回数据通路的累计计数。
func (s *Supervisor) Counters() pipeline.Counters {
	return s.pipeline.Counters()
}

func (s *Supervisor) supervise(ctx context.Context, index int, adapter port.Adapter) {
	desc := adapter.Descriptor()
	var attempts uint64
	for {
		if ctx.Err() != nil {
			return
		}
		s.setRunning(index)
		err := s.runAdapter(ctx, desc, adapter, s.pipeline.Emit)
		if ctx.Err() != nil {
			return
		}
		if err == nil {
			err = errAdapterExited
		}

		attempts++
		delay := backoffDelay(attempts, s.backoffBase, s.backoffMax)
		s.recordFailure(index, err, attempts)
		s.logger.Warn("组件异常，退避后重启",
			"component", desc.Name,
			"version", desc.Version,
			"error", err,
			"restarts", attempts,
			"backoff", delay.String(),
		)

		timer := time.NewTimer(delay)
		select {
		case <-ctx.Done():
			timer.Stop()
			return
		case <-timer.C:
		}
	}
}

// runAdapter 在组件边界恢复 panic，把崩溃转成组件错误并记录堆栈。
func (s *Supervisor) runAdapter(
	ctx context.Context,
	desc port.Descriptor,
	adapter port.Adapter,
	emit port.Emit,
) (err error) {
	defer func() {
		if recovered := recover(); recovered != nil {
			s.logger.Error("适配器 panic",
				"component", desc.Name,
				"version", desc.Version,
				"panic", recovered,
				"stack", string(debug.Stack()),
			)
			err = fmt.Errorf("适配器 %q panic：%v", desc.Name, recovered)
		}
	}()
	return adapter.Run(ctx, emit)
}

func (s *Supervisor) setRunning(index int) {
	s.mu.Lock()
	defer s.mu.Unlock()

	s.components[index].state = StateRunning
}

func (s *Supervisor) recordFailure(index int, err error, attempts uint64) {
	s.mu.Lock()
	defer s.mu.Unlock()

	s.components[index].state = StateBackoff
	s.components[index].restarts = attempts
	s.components[index].lastError = err.Error()
}

// backoffDelay 返回第 attempts 次连续失败后的退避时长：从 base 起翻倍，
// 上限为 max。
func backoffDelay(attempts uint64, base, maxDelay time.Duration) time.Duration {
	delay := base
	for attempt := uint64(1); attempt < attempts; attempt++ {
		if delay >= maxDelay {
			break
		}
		delay *= 2
	}
	if delay > maxDelay {
		return maxDelay
	}
	return delay
}
