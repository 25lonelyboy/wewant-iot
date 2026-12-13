// Package port 定义核心与南向适配器、北向传输之间的最小端口，是唯一收口。
//
// 两类实现只依赖本包、模型与平台；核心的反向依赖由门禁拦截（ADR-0023）。
package port

import (
	"context"
	"wewant-iot/gateway/internal/model"
)

// Descriptor 是组件在日志、指标与健康快照中的标识。
type Descriptor struct {
	// Name 是组件名称，在同一装配内唯一。
	Name string
	// Version 是组件版本。
	Version string
}

// Emit 把一批原始点位值交给核心。ctx 取消即返回；投递失败时返回错误，
// 调用方不得忽略。
type Emit func(ctx context.Context, batch model.Batch) error

// Adapter 是南向适配器端口：阻塞式运行，ctx 取消即返回。
//
// 启动失败与运行失败共用返回值这一个出口；核心按错误退避重启，不采用
// Start/Stop 两段式。
type Adapter interface {
	// Descriptor 返回组件标识，调用不阻塞。
	Descriptor() Descriptor
	// Run 阻塞运行采集循环，通过 emit 上报批次，直到 ctx 取消或出错。
	Run(ctx context.Context, emit Emit) error
}

// Transport 是北向传输端口：阻塞式发送，ctx 取消即返回。
//
// Send 被数据通路串行调用；投递失败返回错误，由数据通路计数并回报给
// 发射方。
type Transport interface {
	// Descriptor 返回组件标识，调用不阻塞。
	Descriptor() Descriptor
	// Send 阻塞发送一批原始点位值，直到送达、ctx 取消或出错。
	Send(ctx context.Context, batch model.Batch) error
}
