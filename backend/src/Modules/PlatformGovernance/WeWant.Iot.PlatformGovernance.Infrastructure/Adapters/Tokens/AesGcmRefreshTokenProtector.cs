using System.Security.Cryptography;
using System.Text;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Adapters.Tokens;

/// <summary>
/// refresh 宽限材料保护器：从当前签名私钥经 HKDF-SHA256 派生独立 AES-256-GCM 密钥，
/// 只加密保存后继 refresh 令牌；解密失败按无宽限材料处理，密钥与明文不进入日志。
/// </summary>
public sealed class AesGcmRefreshTokenProtector : IRefreshTokenProtector, IDisposable
{
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private static readonly byte[] DerivationInfo = Encoding.UTF8.GetBytes("wewant-iot/refresh-grace/v1");
    private readonly AesGcm aes;

    public AesGcmRefreshTokenProtector(PlatformAuthOptions options)
    {
        var privateKeyBytes = options.SigningKey.ExportPkcs8PrivateKey();
        try
        {
            var key = HKDF.DeriveKey(
                HashAlgorithmName.SHA256,
                privateKeyBytes,
                outputLength: 32,
                salt: null,
                info: DerivationInfo);
            this.aes = new AesGcm(key, TagBytes);
            CryptographicOperations.ZeroMemory(key);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(privateKeyBytes);
        }
    }

    public string Protect(string refreshToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);
        var plaintext = Encoding.UTF8.GetBytes(refreshToken);
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagBytes];
        this.aes.Encrypt(nonce, plaintext, ciphertext, tag);

        var payload = new byte[NonceBytes + TagBytes + ciphertext.Length];
        nonce.CopyTo(payload, 0);
        tag.CopyTo(payload, NonceBytes);
        ciphertext.CopyTo(payload, NonceBytes + TagBytes);
        return Convert.ToBase64String(payload);
    }

    public string? TryUnprotect(string protectedRefreshToken)
    {
        if (string.IsNullOrWhiteSpace(protectedRefreshToken))
        {
            return null;
        }

        try
        {
            var payload = Convert.FromBase64String(protectedRefreshToken);
            if (payload.Length <= NonceBytes + TagBytes)
            {
                return null;
            }

            var nonce = payload.AsSpan(0, NonceBytes);
            var tag = payload.AsSpan(NonceBytes, TagBytes);
            var ciphertext = payload.AsSpan(NonceBytes + TagBytes);
            var plaintext = new byte[ciphertext.Length];
            this.aes.Decrypt(nonce, ciphertext, tag, plaintext);
            return Encoding.UTF8.GetString(plaintext);
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException)
        {
            return null;
        }
    }

    public void Dispose() => this.aes.Dispose();
}
