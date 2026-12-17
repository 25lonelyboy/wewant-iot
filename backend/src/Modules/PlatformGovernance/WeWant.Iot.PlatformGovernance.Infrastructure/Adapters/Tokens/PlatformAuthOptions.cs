using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using WeWant.Iot.Framework.Platform;
using WeWant.Iot.PlatformGovernance.Core.Application.Authentication;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Adapters.Tokens;

/// <summary>
/// 认证配置：<c>Platform:Auth</c> 下的令牌时长、签名密钥与已轮换公钥；缺失或非法时启动失败。
/// 密钥材料不进入异常消息、日志或序列化输出。
/// </summary>
public sealed class PlatformAuthOptions : IDisposable
{
    public const string AccessTokenLifetimeKey = "Platform:Auth:AccessTokenLifetime";
    public const string RefreshTokenIdleLifetimeKey = "Platform:Auth:RefreshTokenIdleLifetime";
    public const string RefreshTokenAbsoluteLifetimeKey = "Platform:Auth:RefreshTokenAbsoluteLifetime";
    public const string RefreshReuseGraceKey = "Platform:Auth:RefreshReuseGrace";
    public const string SigningKeyIdKey = "Platform:Auth:SigningKeyId";
    public const string SigningKeyKey = "Platform:Auth:SigningKey";
    public const string RetiredSigningKeysKey = "Platform:Auth:RetiredSigningKeys";

    private static readonly TimeSpan DefaultAccessTokenLifetime = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan DefaultRefreshTokenIdleLifetime = TimeSpan.FromHours(8);
    private static readonly TimeSpan DefaultRefreshTokenAbsoluteLifetime = TimeSpan.FromDays(7);
    private static readonly TimeSpan DefaultRefreshReuseGrace = TimeSpan.FromSeconds(30);

    private PlatformAuthOptions(
        string signingKeyId,
        ECDsa signingKey,
        IReadOnlyDictionary<string, ECDsa> retiredSigningKeys,
        AuthTokenPolicy policy)
    {
        this.SigningKeyId = signingKeyId;
        this.SigningKey = signingKey;
        this.RetiredSigningKeys = retiredSigningKeys;
        this.Policy = policy;
    }

    internal string SigningKeyId { get; }

    internal ECDsa SigningKey { get; }

    internal IReadOnlyDictionary<string, ECDsa> RetiredSigningKeys { get; }

    public AuthTokenPolicy Policy { get; }

    public static PlatformAuthOptions Load(IConfiguration configuration)
    {
        var problems = new List<string>();

        var accessOk = TryReadDuration(
            configuration,
            AccessTokenLifetimeKey,
            DefaultAccessTokenLifetime,
            problems,
            out var accessTokenLifetime);
        var idleOk = TryReadDuration(
            configuration,
            RefreshTokenIdleLifetimeKey,
            DefaultRefreshTokenIdleLifetime,
            problems,
            out var refreshTokenIdleLifetime);
        var absoluteOk = TryReadDuration(
            configuration,
            RefreshTokenAbsoluteLifetimeKey,
            DefaultRefreshTokenAbsoluteLifetime,
            problems,
            out var refreshTokenAbsoluteLifetime);
        var graceOk = TryReadDuration(
            configuration,
            RefreshReuseGraceKey,
            DefaultRefreshReuseGrace,
            problems,
            out var refreshReuseGrace);

        if (accessOk && idleOk && accessTokenLifetime > refreshTokenIdleLifetime)
        {
            problems.Add($"{AccessTokenLifetimeKey} 不能超过 {RefreshTokenIdleLifetimeKey}");
        }

        if (idleOk && absoluteOk && refreshTokenIdleLifetime > refreshTokenAbsoluteLifetime)
        {
            problems.Add($"{RefreshTokenIdleLifetimeKey} 不能超过 {RefreshTokenAbsoluteLifetimeKey}");
        }

        var signingKeyId = configuration[SigningKeyIdKey]?.Trim();
        if (string.IsNullOrWhiteSpace(signingKeyId))
        {
            problems.Add($"{SigningKeyIdKey} 缺失");
            signingKeyId = null;
        }

        ECDsa? signingKey = null;
        var rawSigningKey = configuration[SigningKeyKey];
        if (string.IsNullOrWhiteSpace(rawSigningKey))
        {
            problems.Add($"{SigningKeyKey} 缺失");
        }
        else if (!EcSigningKeys.TryLoadPrivateKey(rawSigningKey, out signingKey))
        {
            problems.Add($"{SigningKeyKey} 不是合法的 ES256（P-256）私钥");
        }

        var retiredSigningKeys = new Dictionary<string, ECDsa>(StringComparer.Ordinal);
        foreach (var child in configuration.GetSection(RetiredSigningKeysKey).GetChildren())
        {
            if (string.IsNullOrWhiteSpace(child.Key))
            {
                continue;
            }

            if (signingKeyId is not null && string.Equals(child.Key, signingKeyId, StringComparison.Ordinal))
            {
                problems.Add($"{child.Path} 不能与 {SigningKeyIdKey} 使用同一标识");
                continue;
            }

            if (string.IsNullOrWhiteSpace(child.Value))
            {
                problems.Add($"{child.Path} 缺失");
                continue;
            }

            if (!EcSigningKeys.TryLoadPublicKey(child.Value, out var retiredKey))
            {
                problems.Add($"{child.Path} 不是合法的 ES256（P-256）公钥");
                continue;
            }

            retiredSigningKeys[child.Key] = retiredKey!;
        }

        if (problems.Count > 0)
        {
            DisposeKeys(signingKey, retiredSigningKeys);
            throw new PlatformConfigurationException(
                $"平台认证配置校验失败：{string.Join("；", problems)}。");
        }

        return new PlatformAuthOptions(
            signingKeyId!,
            signingKey!,
            retiredSigningKeys,
            new AuthTokenPolicy(accessTokenLifetime, refreshTokenIdleLifetime, refreshTokenAbsoluteLifetime, refreshReuseGrace));
    }

    public void Dispose() => DisposeKeys(this.SigningKey, this.RetiredSigningKeys);

    private static bool TryReadDuration(
        IConfiguration configuration,
        string key,
        TimeSpan defaultValue,
        List<string> problems,
        out TimeSpan value)
    {
        var raw = configuration[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            value = defaultValue;
            return true;
        }

        if (!TimeSpan.TryParse(raw, CultureInfo.InvariantCulture, out value) || value <= TimeSpan.Zero)
        {
            problems.Add($"{key} 必须是大于 0 的时长");
            return false;
        }

        return true;
    }

    private static void DisposeKeys(ECDsa? signingKey, IReadOnlyDictionary<string, ECDsa> retiredKeys)
    {
        signingKey?.Dispose();
        foreach (var retiredKey in retiredKeys.Values)
        {
            retiredKey.Dispose();
        }
    }
}
