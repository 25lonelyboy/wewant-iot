using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using WeWant.Iot.PlatformGovernance.Adapters.Tokens;

namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// 认证配置启动闸门：宿主启动任务解析 <see cref="PlatformAuthOptions"/>，
/// 密钥、密钥标识或时长缺失或非法都在启动阶段抛出并让启动失败，不推迟到首个请求。
/// </summary>
internal sealed class PlatformGovernanceAuthenticationStartupValidator(IServiceProvider services) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        // 在启动任务中解析认证配置，使配置缺失或非法在启动即失败。
        _ = services.GetRequiredService<PlatformAuthOptions>();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
