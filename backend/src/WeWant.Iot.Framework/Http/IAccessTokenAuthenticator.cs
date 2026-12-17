namespace WeWant.Iot.Framework.Http;

/// <summary>
/// 平台 access 令牌认证契约：输入 Bearer 令牌字符串，输出账号、租户、会话与强制改密声明，
/// 或认证失败；公共技术层只依赖该契约，由平台治理模块提供 ES256 实现（ADR-0025）。
/// </summary>
public interface IAccessTokenAuthenticator
{
    /// <summary>
    /// 校验 access 令牌并解析主体声明；任何无效、过期或签名不符的令牌都按失败返回，不抛出异常。
    /// </summary>
    ValueTask<AccessTokenAuthenticationResult> AuthenticateAsync(
        string accessToken,
        CancellationToken cancellationToken);
}
