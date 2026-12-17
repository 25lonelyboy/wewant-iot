using System.Security.Cryptography;

namespace WeWant.Iot.PlatformGovernance.Infrastructure.Adapters.Tokens;

/// <summary>
/// ES256 签名密钥解析：接受 PEM 或 Base64 DER 的 P-256 私钥/公钥，拒绝非 256 位曲线与无效材料。
/// </summary>
internal static class EcSigningKeys
{
    private const int Es256KeySizeBits = 256;

    public static bool TryLoadPrivateKey(string? raw, out ECDsa? key) => TryLoad(raw, requirePrivate: true, out key);

    public static bool TryLoadPublicKey(string? raw, out ECDsa? key) => TryLoad(raw, requirePrivate: false, out key);

    private static bool TryLoad(string? raw, bool requirePrivate, out ECDsa? key)
    {
        key = null;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var text = raw.Trim();
        var candidate = ECDsa.Create();
        try
        {
            if (text.StartsWith("-----BEGIN", StringComparison.Ordinal))
            {
                candidate.ImportFromPem(text);
            }
            else if (!TryImportDer(candidate, Convert.FromBase64String(text), requirePrivate))
            {
                candidate.Dispose();
                return false;
            }

            if (candidate.KeySize != Es256KeySizeBits)
            {
                candidate.Dispose();
                return false;
            }

            if (requirePrivate)
            {
                _ = candidate.ExportParameters(includePrivateParameters: true);
            }

            key = candidate;
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or CryptographicException or FormatException)
        {
            candidate.Dispose();
            return false;
        }
    }

    private static bool TryImportDer(ECDsa key, byte[] bytes, bool requirePrivate)
    {
        if (requirePrivate)
        {
            try
            {
                key.ImportPkcs8PrivateKey(bytes, out _);
                return true;
            }
            catch (CryptographicException)
            {
            }

            try
            {
                key.ImportECPrivateKey(bytes, out _);
                return true;
            }
            catch (CryptographicException)
            {
                return false;
            }
        }

        try
        {
            key.ImportSubjectPublicKeyInfo(bytes, out _);
            return true;
        }
        catch (CryptographicException)
        {
        }

        try
        {
            key.ImportPkcs8PrivateKey(bytes, out _);
            return true;
        }
        catch (CryptographicException)
        {
        }

        try
        {
            key.ImportECPrivateKey(bytes, out _);
            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
