package main

import (
	"context"
	"io"
	"log/slog"
	"testing"
	"wewant-iot/gateway/internal/supervisor"
)

func discardLogger() *slog.Logger {
	return slog.New(slog.NewTextHandler(io.Discard, nil))
}

func TestServeMapsStopTimeoutToExitOne(t *testing.T) {
	t.Parallel()

	code := serve(
		context.Background(),
		discardLogger(),
		func(context.Context) error { return supervisor.ErrStopTimeout },
		nil,
	)
	if code != 1 {
		t.Fatalf("退出码 = %d，期望 1", code)
	}
}

func TestServeReturnsZeroOnCleanExit(t *testing.T) {
	t.Parallel()

	ctx, cancel := context.WithCancel(context.Background())
	cancel()

	code := serve(ctx, discardLogger(), func(context.Context) error { return nil }, nil)
	if code != 0 {
		t.Fatalf("退出码 = %d，期望 0", code)
	}
}
