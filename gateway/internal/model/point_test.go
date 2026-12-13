package model

import (
	"testing"
	"time"
)

func TestValuesCarryKindAndData(t *testing.T) {
	t.Parallel()

	number := NumberValue(12.5)
	if number.Kind() != ValueKindNumber {
		t.Fatalf("数值点值种类 = %v，期望 %v", number.Kind(), ValueKindNumber)
	}
	if v, ok := number.Number(); !ok || v != 12.5 {
		t.Fatalf("Number() = %v, %v；期望 12.5, true", v, ok)
	}
	if _, ok := number.Bool(); ok {
		t.Fatal("数值点值不得以布尔读取")
	}
	if _, ok := number.Text(); ok {
		t.Fatal("数值点值不得以文本读取")
	}

	boolean := BoolValue(true)
	if boolean.Kind() != ValueKindBool {
		t.Fatalf("布尔点值种类 = %v，期望 %v", boolean.Kind(), ValueKindBool)
	}
	if v, ok := boolean.Bool(); !ok || !v {
		t.Fatalf("Bool() = %v, %v；期望 true, true", v, ok)
	}

	text := TextValue("运行")
	if text.Kind() != ValueKindText {
		t.Fatalf("文本点值种类 = %v，期望 %v", text.Kind(), ValueKindText)
	}
	if v, ok := text.Text(); !ok || v != "运行" {
		t.Fatalf("Text() = %q, %v；期望 运行, true", v, ok)
	}
}

func TestZeroValueHasNoKind(t *testing.T) {
	t.Parallel()

	var zero Value
	if zero.Kind() != ValueKindUnknown {
		t.Fatalf("零值点值种类 = %v，期望 %v", zero.Kind(), ValueKindUnknown)
	}
	if _, ok := zero.Number(); ok {
		t.Fatal("零值点值不得以数值读取")
	}
	if _, ok := zero.Bool(); ok {
		t.Fatal("零值点值不得以布尔读取")
	}
	if _, ok := zero.Text(); ok {
		t.Fatal("零值点值不得以文本读取")
	}
}

func TestPointCarriesRawFieldsAndEventTime(t *testing.T) {
	t.Parallel()

	at := time.Date(2026, 12, 13, 8, 30, 0, 0, time.UTC)
	point := Point{
		DeviceCode: "SMT-01",
		PointID:    "temperature",
		Value:      NumberValue(23.5),
		EventTime:  at,
	}

	if point.DeviceCode != "SMT-01" || point.PointID != "temperature" {
		t.Fatalf("点位身份 = %q/%q", point.DeviceCode, point.PointID)
	}
	if point.Value.Kind() != ValueKindNumber {
		t.Fatalf("点位值种类 = %v，期望数值", point.Value.Kind())
	}
	if !point.EventTime.Equal(at) {
		t.Fatalf("事件时刻 = %v，期望 %v", point.EventTime, at)
	}
}
