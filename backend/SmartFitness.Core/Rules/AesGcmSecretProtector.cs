using System.Security.Cryptography;
using System.Text;

namespace SmartFitness.Core.Rules;

/// <summary>
/// Mã hóa và giải mã khóa bí mật bằng AES-256-GCM (nonce 12 bytes, tag 16 bytes).
/// CiphertextBase64 lưu gộp [tag 16 bytes || ciphertext] để giữ gọn schema DB.
/// </summary>
public static class AesGcmSecretProtector
{
    public const int NonceSizeBytes = 12;
    public const int TagSizeBytes = 16;
    public const int KeySizeBytes = 32;

    public static byte[] DeriveKey(string secret)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            throw new ArgumentException("Khóa mã hóa không được để trống.", nameof(secret));
        }

        return SHA256.HashData(Encoding.UTF8.GetBytes(secret.Trim()));
    }

    public static (string CiphertextBase64, string IvBase64) Encrypt(string plaintext, byte[] keyBytes)
    {
        ArgumentNullException.ThrowIfNull(plaintext);
        ValidateKey(keyBytes);

        var plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
        var nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
        var packed = new byte[TagSizeBytes + plaintextBytes.Length];

        var tagSpan = packed.AsSpan(0, TagSizeBytes);
        var cipherSpan = packed.AsSpan(TagSizeBytes);

        using var aesGcm = new AesGcm(keyBytes, TagSizeBytes);
        aesGcm.Encrypt(nonce, plaintextBytes, cipherSpan, tagSpan);

        return (Convert.ToBase64String(packed), Convert.ToBase64String(nonce));
    }

    public static string Decrypt(string ciphertextBase64, string ivBase64, byte[] keyBytes)
    {
        if (string.IsNullOrWhiteSpace(ciphertextBase64))
        {
            throw new ArgumentException("Dữ liệu mã hóa không được để trống.", nameof(ciphertextBase64));
        }

        if (string.IsNullOrWhiteSpace(ivBase64))
        {
            throw new ArgumentException("IV mã hóa không được để trống.", nameof(ivBase64));
        }

        ValidateKey(keyBytes);

        var packed = Convert.FromBase64String(ciphertextBase64);
        if (packed.Length < TagSizeBytes)
        {
            throw new CryptographicException("Dữ liệu mã hóa không hợp lệ hoặc bị hỏng.");
        }

        var nonce = Convert.FromBase64String(ivBase64);
        if (nonce.Length != NonceSizeBytes)
        {
            throw new CryptographicException("Độ dài IV không hợp lệ.");
        }

        var tagSpan = packed.AsSpan(0, TagSizeBytes);
        var cipherSpan = packed.AsSpan(TagSizeBytes);
        var plaintextBytes = new byte[cipherSpan.Length];

        using var aesGcm = new AesGcm(keyBytes, TagSizeBytes);
        aesGcm.Decrypt(nonce, cipherSpan, tagSpan, plaintextBytes);

        return Encoding.UTF8.GetString(plaintextBytes);
    }

    public static string BuildKeyHint(string rawApiKey)
    {
        var trimmed = (rawApiKey ?? string.Empty).Trim();
        if (trimmed.Length <= 4)
        {
            return "****";
        }

        return "..." + trimmed[^4..];
    }

    private static void ValidateKey(byte[] keyBytes)
    {
        if (keyBytes is null || keyBytes.Length != KeySizeBytes)
        {
            throw new ArgumentException("Khóa AES-256-GCM phải có độ dài đúng 32 bytes.", nameof(keyBytes));
        }
    }
}
