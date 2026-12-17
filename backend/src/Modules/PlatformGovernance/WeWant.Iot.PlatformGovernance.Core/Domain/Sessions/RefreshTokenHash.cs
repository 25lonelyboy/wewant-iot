using System.Security.Cryptography;
using System.Text;

namespace WeWant.Iot.PlatformGovernance.Core.Domain.Sessions;

/// <summary>
/// refresh 令牌哈希：库中只落 SHA-256，明文令牌只出现在签发响应与 Cookie 中。
/// </summary>
public static class RefreshTokenHash
{
    public const int HashBytes = 32;

    public static byte[] Compute(string token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        return SHA256.HashData(Encoding.UTF8.GetBytes(token));
    }
}
