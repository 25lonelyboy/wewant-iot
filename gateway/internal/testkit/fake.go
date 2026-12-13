// Package testkit 提供测试用的假南向适配器与假北向传输。
//
// 只允许测试代码引用；depguard 无法区分测试文件，该约束由命名与评审保证。
package testkit

import (
	"context"
	"wewant-iot/gateway/internal/model"
	"wewant-iot/gateway/internal/port"
)

var (
	_ port.Adapter   = (*FakeAdapter)(nil)
	_ port.Transport = (*FakeTransport)(nil)
)

// Descriptor 构造测试用组件标识，版本固定为 test。
func Descriptor(name string) port.Descriptor {
	return port.Descriptor{Name: name, Version: "test"}
}

// BatchOf 构造只含一个数值点位的批次，点位标识即批次标记。
func BatchOf(pointID string) model.Batch {
	return model.Batch{{
		DeviceCode: "dev-1",
		PointID:    pointID,
		Value:      model.NumberValue(1),
	}}
}

// FakeAdapter 以函数字段实现适配器端口，供测试注入采集行为。
type FakeAdapter struct {
	// Desc 是组件标识。
	Desc port.Descriptor
	// RunFunc 是 Run 的行为，必须遵守 ctx 取消即返回的端口约定。
	RunFunc func(ctx context.Context, emit port.Emit) error
}

// Descriptor 返回组件标识。
func (f *FakeAdapter) Descriptor() port.Descriptor {
	return f.Desc
}

// Run 调用注入的 RunFunc。
func (f *FakeAdapter) Run(ctx context.Context, emit port.Emit) error {
	return f.RunFunc(ctx, emit)
}

// FakeTransport 以函数字段实现传输端口，供测试注入投递行为。
type FakeTransport struct {
	// Desc 是组件标识。
	Desc port.Descriptor
	// SendFunc 是 Send 的行为，必须遵守 ctx 取消即返回的端口约定。
	SendFunc func(ctx context.Context, batch model.Batch) error
}

// Descriptor 返回组件标识。
func (f *FakeTransport) Descriptor() port.Descriptor {
	return f.Desc
}

// Send 调用注入的 SendFunc。
func (f *FakeTransport) Send(ctx context.Context, batch model.Batch) error {
	return f.SendFunc(ctx, batch)
}
