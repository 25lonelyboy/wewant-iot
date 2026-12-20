namespace WeWant.Iot.PlatformGovernance.Features.Authentication;

/// <summary>
/// access 令牌校验端口：输入 Bearer 令牌字符串，输出账号、租户、会话与强制改密声明，或认证失败；
/// 生产实现为 ES256 适配器，测试替身经同一端口注入（ADR-0025、ADR-0028）。
/// </summary>
internal interface IAccessTokenAuthenticator
{
    /// <summary>
    /// 校验 access 令牌并解析主体声明；任何无效、过期或签名不符的令牌都按失败返回，不抛出异常。
    /// </summary>
    ValueTask<AccessTokenAuthenticationResult> AuthenticateAsync(
        string accessToken,
        CancellationToken cancellationToken);
}
