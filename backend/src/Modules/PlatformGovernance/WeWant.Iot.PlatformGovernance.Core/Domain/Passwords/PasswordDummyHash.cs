namespace WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;

/// <summary>
/// 固定假哈希：未知账号、停用账号或无需校验登录密码时执行一次完整 Argon2id 校验以削弱时序差异，
/// 不对应任何真实登录密码。
/// </summary>
public static class PasswordDummyHash
{
    public const string Encoded =
        "$argon2id$v=19$m=19456,t=2,p=1$Bcn20pr4eT5aaQT67CRvvg$wH9qObogC0EGOB6FNKYBkvQ8XGKxwoD6Bcv82yeEAcU";
}
