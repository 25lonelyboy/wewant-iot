using System.Globalization;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using WeWant.Iot.Framework.Http;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;
using Claim = System.Security.Claims.Claim;
using ClaimsIdentity = System.Security.Claims.ClaimsIdentity;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Adapters.Tokens;

/// <summary>
/// ES256 access 令牌实现：固定签发者/受众、P-256 密钥与 30 秒时钟偏差；签发使用当前密钥，
/// 验签同时接受当前密钥与已轮换公钥，主体只含账号、租户、会话与强制改密声明。
/// </summary>
public sealed class Es256AccessTokenService : IAccessTokenIssuer, IAccessTokenAuthenticator
{
    internal const string IssuerName = "wewant-iot";
    internal const string AudienceName = "wewant-iot-api";
    internal static readonly TimeSpan ClockSkew = TimeSpan.FromSeconds(30);

    private readonly PlatformAuthOptions options;
    private readonly TimeProvider timeProvider;
    private readonly JsonWebTokenHandler handler = new();
    private readonly SigningCredentials signingCredentials;
    private readonly TokenValidationParameters validationParameters;

    public Es256AccessTokenService(PlatformAuthOptions options, TimeProvider timeProvider)
    {
        this.options = options;
        this.timeProvider = timeProvider;
        var activeKey = CreateKey(options.SigningKey, options.SigningKeyId);
        this.signingCredentials = new SigningCredentials(activeKey, SecurityAlgorithms.EcdsaSha256);

        var validationKeys = new List<SecurityKey> { activeKey };
        foreach (var retiredKey in options.RetiredSigningKeys)
        {
            validationKeys.Add(CreateKey(retiredKey.Value, retiredKey.Key));
        }

        this.validationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = IssuerName,
            ValidateAudience = true,
            ValidAudience = AudienceName,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ClockSkew = ClockSkew,
            LifetimeValidator = this.IsWithinLifetime,
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = validationKeys,
            RequireSignedTokens = true,
            ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
        };
    }

    public IssuedAccessToken Issue(
        Guid accountId,
        Guid tenantId,
        Guid sessionId,
        bool passwordChangeRequired,
        DateTimeOffset issuedAt)
    {
        var expiresAt = issuedAt.Add(this.options.Policy.AccessTokenLifetime);
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = IssuerName,
            Audience = AudienceName,
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            Subject = new ClaimsIdentity(
            [
                new Claim(PlatformAuthentication.AccountIdClaim, accountId.ToString("D")),
                new Claim(PlatformAuthentication.TenantIdClaim, tenantId.ToString("D")),
                new Claim(PlatformAuthentication.SessionIdClaim, sessionId.ToString("D")),
                new Claim(
                    PlatformAuthentication.PasswordChangeRequiredClaim,
                    passwordChangeRequired ? "true" : "false"),
            ]),
            SigningCredentials = this.signingCredentials,
        };
        return new IssuedAccessToken(this.handler.CreateToken(descriptor), expiresAt);
    }

    public async ValueTask<AccessTokenAuthenticationResult> AuthenticateAsync(
        string accessToken,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return AccessTokenAuthenticationResult.Failed();
        }

        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            var validation = await this.handler
                .ValidateTokenAsync(accessToken, this.validationParameters)
                .ConfigureAwait(false);
            if (!validation.IsValid || validation.Claims is null)
            {
                return AccessTokenAuthenticationResult.Failed();
            }

            if (!TryReadGuid(validation.Claims, PlatformAuthentication.AccountIdClaim, out var accountId)
                || !TryReadGuid(validation.Claims, PlatformAuthentication.TenantIdClaim, out var tenantId)
                || !TryReadGuid(validation.Claims, PlatformAuthentication.SessionIdClaim, out var sessionId)
                || !TryReadBool(validation.Claims, PlatformAuthentication.PasswordChangeRequiredClaim, out var passwordChangeRequired))
            {
                return AccessTokenAuthenticationResult.Failed();
            }

            return AccessTokenAuthenticationResult.Success(
                new AccessTokenPrincipal(accountId, tenantId, sessionId, passwordChangeRequired));
        }
        catch (Exception)
        {
            return AccessTokenAuthenticationResult.Failed();
        }
    }

    private static ECDsaSecurityKey CreateKey(System.Security.Cryptography.ECDsa ecdsa, string keyId) => new(ecdsa)
    {
        KeyId = keyId,
        // 每把密钥独占签名提供器缓存，避免同 KeyId 复用时命中已释放密钥的全局缓存。
        CryptoProviderFactory = new CryptoProviderFactory(),
    };

    private bool IsWithinLifetime(
        DateTime? notBefore,
        DateTime? expires,
        SecurityToken securityToken,
        TokenValidationParameters validationParameters)
    {
        if (expires is null)
        {
            return false;
        }

        var now = this.timeProvider.GetUtcNow().UtcDateTime;
        if (notBefore is { } start && now.Add(ClockSkew) < start)
        {
            return false;
        }

        return now <= expires.Value.Add(ClockSkew);
    }

    private static bool TryReadGuid(IDictionary<string, object> claims, string claimType, out Guid value)
    {
        value = Guid.Empty;
        return claims.TryGetValue(claimType, out var raw)
            && raw is not null
            && Guid.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), out value);
    }

    private static bool TryReadBool(IDictionary<string, object> claims, string claimType, out bool value)
    {
        value = false;
        if (!claims.TryGetValue(claimType, out var raw) || raw is null)
        {
            return false;
        }

        if (raw is bool boolean)
        {
            value = boolean;
            return true;
        }

        return bool.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), out value);
    }
}
