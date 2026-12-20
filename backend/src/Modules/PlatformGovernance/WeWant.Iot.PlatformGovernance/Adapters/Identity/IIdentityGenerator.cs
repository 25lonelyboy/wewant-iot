namespace WeWant.Iot.PlatformGovernance.Adapters.Identity;

/// <summary>
/// 模块内的标识生成端口；基础设施实现转发到平台标识契约。
/// </summary>
internal interface IIdentityGenerator
{
    Guid NewId();
}
