namespace WeWant.Iot.PlatformGovernance.Adapters.Tokens;

/// <summary>
/// refresh 宽限材料保护端口：旧令牌只保存后继令牌的加密副本，解密失败或材料缺失按不可用处理。
/// </summary>
internal interface IRefreshTokenProtector
{
    string Protect(string refreshToken);

    string? TryUnprotect(string protectedRefreshToken);
}
