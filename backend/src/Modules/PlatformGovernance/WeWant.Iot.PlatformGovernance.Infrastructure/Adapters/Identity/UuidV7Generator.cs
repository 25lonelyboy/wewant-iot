using WeWant.Iot.Framework.Identity;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Adapters.Identity;

/// <summary>
/// UUIDv7 标识生成器：平台治理模块是首个使用标识的业务模块，实现平台标识契约并供模块内端口复用。
/// </summary>
public sealed class UuidV7Generator : IIdentityGenerator, IPlatformIdGenerator
{
    public Guid NewId() => Guid.CreateVersion7();
}
