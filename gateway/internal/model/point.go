// Package model 定义网关核心共享的原始点位模型。
//
// 原始点位值只承载设备编码、点位标识、强类型值与事件时刻。质量码、序列号、
// 批次与接收时刻属于北向契约，按 ADR-0016 后置，不在本模型内发明。
package model

import "time"

// ValueKind 是强类型点值的种类。
type ValueKind uint8

const (
	// ValueKindUnknown 是零值点值的种类，不可读取任何数据。
	ValueKindUnknown ValueKind = iota
	// ValueKindNumber 表示数值点值。
	ValueKindNumber
	// ValueKindBool 表示布尔点值。
	ValueKindBool
	// ValueKindText 表示文本点值。
	ValueKindText
)

// Value 是强类型点值，区分数值、布尔与文本，不使用 any。
type Value struct {
	kind    ValueKind
	number  float64
	boolean bool
	text    string
}

// NumberValue 构造数值点值。
func NumberValue(v float64) Value {
	return Value{kind: ValueKindNumber, number: v}
}

// BoolValue 构造布尔点值。
func BoolValue(v bool) Value {
	return Value{kind: ValueKindBool, boolean: v}
}

// TextValue 构造文本点值。
func TextValue(v string) Value {
	return Value{kind: ValueKindText, text: v}
}

// Kind 返回点值种类。
func (v Value) Kind() ValueKind {
	return v.kind
}

// Number 返回数值；点值不是数值时 ok 为 false。
func (v Value) Number() (float64, bool) {
	if v.kind != ValueKindNumber {
		return 0, false
	}
	return v.number, true
}

// Bool 返回布尔值；点值不是布尔时 ok 为 false。
func (v Value) Bool() (bool, bool) {
	if v.kind != ValueKindBool {
		return false, false
	}
	return v.boolean, true
}

// Text 返回文本；点值不是文本时 ok 为 false。
func (v Value) Text() (string, bool) {
	if v.kind != ValueKindText {
		return "", false
	}
	return v.text, true
}

// Point 是一个原始点位值采样。
type Point struct {
	// DeviceCode 是设备编码。
	DeviceCode string
	// PointID 是平台点位标识。
	PointID string
	// Value 是采集到的强类型点值。
	Value Value
	// EventTime 是设备侧打点的事件时刻。
	EventTime time.Time
}

// Batch 是南向适配器一次上报的点位批次，保持采集顺序。
type Batch []Point
