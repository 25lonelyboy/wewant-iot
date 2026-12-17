namespace WeWant.Iot.Framework.Identity;

/// <summary>
/// 平台标识契约：业务模块生成代理主键时只经这里取 UUIDv7，不自行生成随机 GUID（ADR-0020）。
/// 首个使用标识的业务模块提供实现，其他模块通过依赖注入复用。
/// </summary>
public interface IPlatformIdGenerator
{
    Guid NewId();
}
