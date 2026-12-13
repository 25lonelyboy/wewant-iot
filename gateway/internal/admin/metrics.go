package admin

import (
	"wewant-iot/gateway/internal/platform/buildinfo"
	"wewant-iot/gateway/internal/supervisor"

	"github.com/prometheus/client_golang/prometheus"
)

var (
	buildInfoDesc = prometheus.NewDesc(
		"wewant_gateway_build_info",
		"网关构建信息，值恒为 1。",
		[]string{"version", "commit", "go_version"},
		nil,
	)
	componentUpDesc = prometheus.NewDesc(
		"wewant_gateway_component_up",
		"组件存活：运行中为 1，重启退避为 0。",
		[]string{"component", "version"},
		nil,
	)
	componentRestartsDesc = prometheus.NewDesc(
		"wewant_gateway_component_restarts_total",
		"组件本次进程内的累计重启次数。",
		[]string{"component", "version"},
		nil,
	)
	pointsReceivedDesc = prometheus.NewDesc(
		"wewant_gateway_points_received_total",
		"核心接收的点位总数。",
		nil,
		nil,
	)
	pointsDeliveredDesc = prometheus.NewDesc(
		"wewant_gateway_points_delivered_total",
		"北向累计送达的点位数，按传输与批次累加。",
		nil,
		nil,
	)
	deliveryErrorsDesc = prometheus.NewDesc(
		"wewant_gateway_delivery_errors_total",
		"北向投递失败总次数。",
		nil,
		nil,
	)
)

// collector 在每次抓取时读取实时快照，避免维护第二份状态。
type collector struct {
	source Source
	build  buildinfo.Info
}

func newRegistry(source Source, build buildinfo.Info) *prometheus.Registry {
	registry := prometheus.NewRegistry()
	registry.MustRegister(&collector{source: source, build: build})
	return registry
}

func (c *collector) Describe(ch chan<- *prometheus.Desc) {
	ch <- buildInfoDesc
	ch <- componentUpDesc
	ch <- componentRestartsDesc
	ch <- pointsReceivedDesc
	ch <- pointsDeliveredDesc
	ch <- deliveryErrorsDesc
}

func (c *collector) Collect(ch chan<- prometheus.Metric) {
	ch <- prometheus.MustNewConstMetric(
		buildInfoDesc,
		prometheus.GaugeValue,
		1,
		c.build.Version,
		c.build.Commit,
		c.build.GoVersion,
	)

	for _, component := range c.source.Health().Components {
		up := 0.0
		if component.State == supervisor.StateRunning {
			up = 1
		}
		ch <- prometheus.MustNewConstMetric(
			componentUpDesc,
			prometheus.GaugeValue,
			up,
			component.Name,
			component.Version,
		)
		ch <- prometheus.MustNewConstMetric(
			componentRestartsDesc,
			prometheus.CounterValue,
			float64(component.Restarts),
			component.Name,
			component.Version,
		)
	}

	counters := c.source.Counters()
	ch <- prometheus.MustNewConstMetric(
		pointsReceivedDesc,
		prometheus.CounterValue,
		float64(counters.ReceivedPoints),
	)
	ch <- prometheus.MustNewConstMetric(
		pointsDeliveredDesc,
		prometheus.CounterValue,
		float64(counters.DeliveredPoints),
	)
	ch <- prometheus.MustNewConstMetric(
		deliveryErrorsDesc,
		prometheus.CounterValue,
		float64(counters.DeliveryErrors),
	)
}
