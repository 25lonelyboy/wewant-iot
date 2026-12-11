using WeWant.Iot.DeviceAssets.Infrastructure;
using WeWant.Iot.Framework.Modules;
using WeWant.Iot.IntegrationEdge.Infrastructure;

namespace WeWant.Iot.Host;

/// <summary>
/// 宿主的显式模块目录。模块按固定顺序登记：治理、支撑、设备资产、实时监控、生产协同、绩效分析、接入与边缘。
/// </summary>
public static class ModuleCatalog
{
    public static IReadOnlyList<IModule> Create() =>
    [
        new DeviceAssetsModule(),
        new IntegrationEdgeModule(),
    ];
}
