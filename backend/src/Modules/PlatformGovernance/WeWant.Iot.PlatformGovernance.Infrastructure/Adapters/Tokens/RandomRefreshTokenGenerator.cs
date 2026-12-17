using System.Security.Cryptography;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Adapters.Tokens;

/// <summary>
/// 不透明 refresh 令牌生成器：256 位 CSPRNG 随机数，Base64URL 编码，不落任何可预测模式。
/// </summary>
public sealed class RandomRefreshTokenGenerator : IRefreshTokenGenerator
{
    private const int TokenBytes = 32;

    public string GenerateToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(TokenBytes))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
