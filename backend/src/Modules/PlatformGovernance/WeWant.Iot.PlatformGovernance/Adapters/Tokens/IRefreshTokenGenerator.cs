namespace WeWant.Iot.PlatformGovernance.Adapters.Tokens;

/// <summary>
/// 不透明 refresh 令牌生成端口：实现负责提供 256 位密码学随机令牌，领域层只保存其哈希。
/// </summary>
internal interface IRefreshTokenGenerator
{
    string GenerateToken();
}
