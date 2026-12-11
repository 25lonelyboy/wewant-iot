using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace WeWant.Iot.Framework.Platform;

/// <summary>
/// 站点身份的启动闸门：注册为宿主服务，宿主启动解析该服务时由 DI 构造 <see cref="PlatformOptions"/>，
/// 配置缺失或非法都在这一解析时刻抛出并让启动失败，不会推迟到首个请求；<see cref="StartAsync"/>
/// 只在启动成功后记录已通过校验的身份。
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
