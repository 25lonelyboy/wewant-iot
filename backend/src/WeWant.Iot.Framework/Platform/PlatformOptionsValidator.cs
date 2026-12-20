using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace WeWant.Iot.Framework.Platform;

/// <summary>
/// 站点身份 Options 校验器：一次列出全部缺失或非法配置，失败由 Options 管道在启动阶段抛出。
/// </summary>
internal sealed class PlatformOptionsValidator(IConfiguration configuration) : IValidateOptions<PlatformOptions>
{
    public ValidateOptionsResult Validate(string? name, PlatformOptions options)
    {
        var problems = PlatformConfiguration.Validate(configuration);
        return problems.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(problems);
    }
}
