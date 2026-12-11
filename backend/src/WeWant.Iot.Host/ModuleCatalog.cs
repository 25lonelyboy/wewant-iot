using WeWant.Iot.DeviceAssets.Infrastructure;
using WeWant.Iot.Framework.Modules;
using WeWant.Iot.IntegrationEdge.Infrastructure;
using WeWant.Iot.PerformanceAnalytics.Infrastructure;
using WeWant.Iot.PlatformGovernance.Infrastructure;
using WeWant.Iot.PlatformSupport.Infrastructure;
using WeWant.Iot.ProductionCoordination.Infrastructure;
using WeWant.Iot.RealtimeMonitoring.Infrastructure;

namespace WeWant.Iot.Host;

/// <summary>
/// 宿主的显式模块目录。顺序固定为治理、支撑、设备资产、实时监控、生产协同、绩效分析、接入与边缘；
/// 模块新增或遗漏由架构测试的目录覆盖规则抓住，不做反射扫描。
/// </summary>
public static class ModuleCatalog
{
    public static IReadOnlyList<IModule> Create() =>
    [
        new PlatformGovernanceModule(),
        new PlatformSupportModule(),
        new DeviceAssetsModule(),
        new RealtimeMonitoringModule(),
        new ProductionCoordinationModule(),
        new PerformanceAnalyticsModule(),
        new IntegrationEdgeModule(),
    ];
}
