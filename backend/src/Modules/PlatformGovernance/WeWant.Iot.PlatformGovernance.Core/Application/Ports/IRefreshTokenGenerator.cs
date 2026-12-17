namespace WeWant.Iot.PlatformGovernance.Core.Application.Ports;

/// <summary>
/// 不透明 refresh 令牌生成端口：实现负责提供 256 位密码学随机令牌，领域层只保存其哈希。
/// </summary>
public interface IRefreshTokenGenerator
{
    string GenerateToken();
}
