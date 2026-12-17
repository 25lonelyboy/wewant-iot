using WeWant.Iot.Framework.Identity;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Adapters.Identity;

/// <summary>
/// UUIDv7 标识生成器：平台治理模块是首个使用标识的业务模块，实现平台标识契约并供模块内端口复用。
/// 时间戳取自注入的 <see cref="TimeProvider"/>，不直接读系统时钟。
/// </summary>
public sealed class UuidV7Generator(TimeProvider timeProvider) : IIdentityGenerator, IPlatformIdGenerator
{
    public Guid NewId() => Guid.CreateVersion7(timeProvider.GetUtcNow());
}
