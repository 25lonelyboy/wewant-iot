using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;
using WeWant.Iot.PlatformGovernance.Core.Application.Ports;
using WeWant.Iot.PlatformGovernance.Core.Domain.Passwords;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Adapters.Passwords;

/// <summary>
/// Argon2id 登录密码哈希适配器：使用 OWASP 下限参数 m=19 MiB、t=2、p=1，输出含算法与参数的 PHC 自描述哈希；
/// 校验时按哈希内参数重算，参数升级后返回需要重新哈希。
/// </summary>
public sealed class Argon2idPasswordHasher : IPasswordHasher
{
    public const int MemoryKib = 19 * 1024;
    public const int Iterations = 2;
    public const int Parallelism = 1;
    public const int SaltBytes = 16;
    public const int HashBytes = 32;

    private const int MinimumMemoryKib = 8 * 1024;
    private const int MaximumMemoryKib = 1024 * 1024;
    private const int MaximumIterations = 10;
    private const int MaximumParallelism = 16;
    private const int MinimumSaltBytes = 8;
    private const int MaximumSaltBytes = 64;
    private const int MinimumHashBytes = 16;
    private const int MaximumHashBytes = 128;

    public async Task<string> HashAsync(string password, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(password);
        cancellationToken.ThrowIfCancellationRequested();

        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = await DeriveAsync(
            password,
            salt,
            MemoryKib,
            Iterations,
            Parallelism,
            cancellationToken).ConfigureAwait(false);

        return Format(salt, hash, MemoryKib, Iterations, Parallelism);
    }

    public async Task<PasswordVerificationResult> VerifyAsync(
        string password,
        string passwordHash,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (!TryParse(passwordHash, out var parsed))
        {
            return PasswordVerificationResult.Failed;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var computed = await DeriveAsync(
            password,
            parsed.Salt,
            parsed.MemoryKib,
            parsed.Iterations,
            parsed.Parallelism,
            cancellationToken).ConfigureAwait(false);

        if (!CryptographicOperations.FixedTimeEquals(computed, parsed.Hash))
        {
            return PasswordVerificationResult.Failed;
        }

        return parsed.MatchesDefaults
            ? PasswordVerificationResult.Success
            : PasswordVerificationResult.SuccessRehashNeeded;
    }

    private static async Task<byte[]> DeriveAsync(
        string password,
        byte[] salt,
        int memoryKib,
        int iterations,
        int parallelism,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var argon2 = new Argon2id(Encoding.UTF8.GetBytes(PasswordText.Normalize(password)))
        {
            Salt = salt,
            MemorySize = memoryKib,
            Iterations = iterations,
            DegreeOfParallelism = parallelism,
        };
        var result = await argon2.GetBytesAsync(HashBytes).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    private static string Format(byte[] salt, byte[] hash, int memoryKib, int iterations, int parallelism) =>
        $"$argon2id$v=19$m={memoryKib.ToString(CultureInfo.InvariantCulture)},"
        + $"t={iterations.ToString(CultureInfo.InvariantCulture)},"
        + $"p={parallelism.ToString(CultureInfo.InvariantCulture)}$"
        + $"{Base64NoPadding(salt)}${Base64NoPadding(hash)}";

    private static string Base64NoPadding(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=');

    private static bool TryParse(string encoded, out ParsedHash parsed)
    {
        parsed = default;
        var parts = encoded.Split('$');
        if (parts.Length != 6
            || parts[0].Length != 0
            || parts[1] != "argon2id"
            || parts[2] != "v=19")
        {
            return false;
        }

        var parameters = parts[3].Split(',');
        if (parameters.Length != 3
            || !TryReadParameter(parameters[0], "m", out var memoryKib)
            || !TryReadParameter(parameters[1], "t", out var iterations)
            || !TryReadParameter(parameters[2], "p", out var parallelism)
            || memoryKib is < MinimumMemoryKib or > MaximumMemoryKib
            || iterations is < 1 or > MaximumIterations
            || parallelism is < 1 or > MaximumParallelism
            || !TryDecodeBase64(parts[4], out var salt)
            || !TryDecodeBase64(parts[5], out var hash)
            || salt.Length is < MinimumSaltBytes or > MaximumSaltBytes
            || hash.Length is < MinimumHashBytes or > MaximumHashBytes)
        {
            return false;
        }

        parsed = new ParsedHash(
            salt,
            hash,
            memoryKib,
            iterations,
            parallelism,
            memoryKib == MemoryKib && iterations == Iterations && parallelism == Parallelism);
        return true;
    }

    private static bool TryReadParameter(string value, string name, out int parsed)
    {
        parsed = 0;
        var parts = value.Split('=');
        return parts.Length == 2
            && parts[0] == name
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out parsed)
            && parsed > 0;
    }

    private static bool TryDecodeBase64(string value, out byte[] decoded)
    {
        decoded = [];
        try
        {
            var padded = value.PadRight((value.Length + 3) / 4 * 4, '=');
            decoded = Convert.FromBase64String(padded);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private readonly record struct ParsedHash(
        byte[] Salt,
        byte[] Hash,
        int MemoryKib,
        int Iterations,
        int Parallelism,
        bool MatchesDefaults);
}
