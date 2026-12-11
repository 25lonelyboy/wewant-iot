using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace WeWant.Iot.Framework.Platform;

/// <summary>
/// 启动校验器：宿主启动时构造站点身份配置，租户、工厂或工厂时区缺失与非法都让启动失败。
/// 校验发生在启动阶段而不是装配阶段，本地配置与密钥注入完成后才会被读取。
/// </summary>
public sealed class PlatformStartupValidator(
    PlatformOptions platform,
    ILogger<PlatformStartupValidator> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "平台身份校验通过：租户 {TenantId}，工厂 {FactoryId}，工厂时区 {FactoryTimeZoneId}。",
            platform.TenantId,
            platform.FactoryId,
            platform.FactoryTimeZoneId);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
