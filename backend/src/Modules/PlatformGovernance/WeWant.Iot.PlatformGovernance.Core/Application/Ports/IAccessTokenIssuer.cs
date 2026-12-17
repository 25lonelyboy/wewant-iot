namespace WeWant.Iot.PlatformGovernance.Core.Application.Ports;

/// <summary>
/// access 令牌签发端口：由基础设施实现 ES256 签名，领域层不依赖 JWT 库或 ASP.NET Core。
/// </summary>
public interface IAccessTokenIssuer
{
    IssuedAccessToken Issue(
        Guid accountId,
        Guid tenantId,
        Guid sessionId,
        bool passwordChangeRequired,
        DateTimeOffset issuedAt);
}
