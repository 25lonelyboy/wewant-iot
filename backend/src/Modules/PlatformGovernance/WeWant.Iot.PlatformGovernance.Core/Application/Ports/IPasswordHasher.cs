using WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;

namespace WeWant.Iot.PlatformGovernance.Core.Application.Ports;

/// <summary>
/// 登录密码哈希端口：实现封装 Argon2id 参数与自描述哈希格式。
/// </summary>
public interface IPasswordHasher
{
    Task<string> HashAsync(string password, CancellationToken cancellationToken);

    Task<PasswordVerificationResult> VerifyAsync(
        string password,
        string passwordHash,
        CancellationToken cancellationToken);
}
