using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using WeWant.Iot.Framework.Http;

namespace WeWant.Iot.Framework.Platform;

/// <summary>
/// 站点身份与认证实现的启动闸门：注册为宿主服务，宿主启动解析该服务时由 DI 构造 <see cref="PlatformOptions"/>
/// 与 <see cref="IAccessTokenAuthenticator"/>，配置缺失或非法都在这一解析时刻抛出并让启动失败，不会推迟到首个请求；
/// <see cref="StartAsync"/> 只在启动成功后记录已通过校验的身份。
/// </summary>
public sealed class PlatformStartupValidator(
    PlatformOptions platform,
    IAccessTokenAuthenticator accessTokenAuthenticator,
    ILogger<PlatformStartupValidator> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // 构造参数只为在宿主启动时解析认证实现，使配置缺失或非法在启动即失败。
        _ = accessTokenAuthenticator;
        logger.LogInformation(
            "平台身份校验通过：租户 {TenantId}，工厂 {FactoryId}，工厂时区 {FactoryTimeZoneId}。",
            platform.TenantId,
            platform.FactoryId,
            platform.FactoryTimeZoneId);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
