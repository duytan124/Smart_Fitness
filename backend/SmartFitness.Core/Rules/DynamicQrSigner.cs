using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartFitness.Core.Rules;

public enum QrTokenValidationStatus
{
    Valid,
    InvalidFormat,
    InvalidSignature,
    Expired
}

public sealed record DynamicQrPayload(
    [property: JsonPropertyName("jti")] string Jti,
    [property: JsonPropertyName("uid")] string Uid,
    [property: JsonPropertyName("exp")] long Exp);

public sealed record SignedQrTokenResult(
    string Token,
    string Jti,
    DateTimeOffset ExpiresAt,
    int TtlSeconds);

public sealed record DynamicQrVerificationResult(
    QrTokenValidationStatus Status,
    string? Jti = null,
    Guid? MemberId = null,
    DateTimeOffset? ExpiresAt = null);

/// <summary>
/// Ký và xác thực mã QR động check-in theo BR-13:
/// - TTL mặc định 45 giây (cấu hình trong khoảng [30, 60]).
/// - Payload tối giản { jti, uid, exp }, tuyệt đối không chứa email/SĐT/họ tên/PII.
/// - Định dạng: base64url(payloadJson).base64url(HMACSHA256(secret, payloadB64)).
/// </summary>
public static class DynamicQrSigner
{
    public const int DefaultTtlSeconds = 45;
    public const int MinTtlSeconds = 30;
    public const int MaxTtlSeconds = 60;
    public const int ShortCodeLength = 8;

    // Loại bỏ các ký tự dễ nhầm lẫn (0, O, 1, I) để lễ tân nhập tay chính xác hơn.
    private const string ShortCodeAlphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = null,
        PropertyNameCaseInsensitive = false,
        WriteIndented = false
    };

    public static int NormalizeTtlSeconds(int ttlSeconds)
    {
        return Math.Clamp(ttlSeconds, MinTtlSeconds, MaxTtlSeconds);
    }

    public static string GenerateJti()
    {
        return Guid.NewGuid().ToString("N");
    }

    public static string GenerateShortCode(int length = ShortCodeLength)
    {
        if (length <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(length), "Độ dài mã ngắn phải lớn hơn 0.");
        }

        var buffer = new char[length];
        for (var i = 0; i < length; i++)
        {
            buffer[i] = ShortCodeAlphabet[RandomNumberGenerator.GetInt32(ShortCodeAlphabet.Length)];
        }

        return new string(buffer);
    }

    public static string NormalizeShortCode(string? shortCode)
    {
        if (string.IsNullOrWhiteSpace(shortCode))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(shortCode.Length);
        foreach (var ch in shortCode)
        {
            if (char.IsWhiteSpace(ch) || ch == '-')
            {
                continue;
            }

            builder.Append(char.ToUpperInvariant(ch));
        }

        return builder.ToString();
    }

    public static bool IsSignedTokenFormat(string? input)
    {
        return !string.IsNullOrWhiteSpace(input) && input.Contains('.', StringComparison.Ordinal);
    }

    public static SignedQrTokenResult SignToken(
        Guid memberId,
        string secretKey,
        DateTimeOffset nowUtc,
        int ttlSeconds = DefaultTtlSeconds,
        string? jti = null)
    {
        if (memberId == Guid.Empty)
        {
            throw new ArgumentException("MemberId không được rỗng.", nameof(memberId));
        }

        if (string.IsNullOrWhiteSpace(secretKey))
        {
            throw new ArgumentException("Khóa ký QR không được để trống.", nameof(secretKey));
        }

        var effectiveTtl = NormalizeTtlSeconds(ttlSeconds);
        var effectiveJti = string.IsNullOrWhiteSpace(jti) ? GenerateJti() : jti.Trim();
        var expUnixSeconds = nowUtc.ToUnixTimeSeconds() + effectiveTtl;
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(expUnixSeconds);

        var payload = new DynamicQrPayload(
            effectiveJti,
            memberId.ToString("N"),
            expUnixSeconds);

        var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        var payloadB64 = Base64UrlEncode(payloadBytes);
        var signatureBytes = ComputeSignature(payloadB64, secretKey);
        var signatureB64 = Base64UrlEncode(signatureBytes);

        return new SignedQrTokenResult($"{payloadB64}.{signatureB64}", effectiveJti, expiresAt, effectiveTtl);
    }

    public static DynamicQrVerificationResult VerifyToken(
        string? token,
        string secretKey,
        DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(secretKey))
        {
            return new DynamicQrVerificationResult(QrTokenValidationStatus.InvalidFormat);
        }

        var trimmed = token.Trim();
        var parts = trimmed.Split('.');
        if (parts.Length != 2 || string.IsNullOrEmpty(parts[0]) || string.IsNullOrEmpty(parts[1]))
        {
            return new DynamicQrVerificationResult(QrTokenValidationStatus.InvalidFormat);
        }

        var payloadB64 = parts[0];
        var providedSigB64 = parts[1];

        if (!TryBase64UrlDecode(providedSigB64, out var providedSigBytes))
        {
            return new DynamicQrVerificationResult(QrTokenValidationStatus.InvalidFormat);
        }

        var expectedSigBytes = ComputeSignature(payloadB64, secretKey);
        if (!CryptographicOperations.FixedTimeEquals(expectedSigBytes, providedSigBytes))
        {
            // Không giải mã hay tin tưởng uid khi chữ ký không hợp lệ.
            return new DynamicQrVerificationResult(QrTokenValidationStatus.InvalidSignature);
        }

        if (!TryBase64UrlDecode(payloadB64, out var payloadBytes))
        {
            return new DynamicQrVerificationResult(QrTokenValidationStatus.InvalidFormat);
        }

        DynamicQrPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<DynamicQrPayload>(payloadBytes, JsonOptions);
        }
        catch (JsonException)
        {
            return new DynamicQrVerificationResult(QrTokenValidationStatus.InvalidFormat);
        }

        if (payload is null ||
            string.IsNullOrWhiteSpace(payload.Jti) ||
            !Guid.TryParseExact(payload.Uid, "N", out var memberId) ||
            memberId == Guid.Empty ||
            payload.Exp <= 0)
        {
            return new DynamicQrVerificationResult(QrTokenValidationStatus.InvalidFormat);
        }

        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(payload.Exp);
        if (nowUtc.ToUnixTimeSeconds() >= payload.Exp)
        {
            return new DynamicQrVerificationResult(
                QrTokenValidationStatus.Expired,
                payload.Jti,
                memberId,
                expiresAt);
        }

        return new DynamicQrVerificationResult(
            QrTokenValidationStatus.Valid,
            payload.Jti,
            memberId,
            expiresAt);
    }

    public static string Base64UrlEncode(ReadOnlySpan<byte> bytes)
    {
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    public static bool TryBase64UrlDecode(string input, out byte[] bytes)
    {
        bytes = [];
        if (string.IsNullOrEmpty(input))
        {
            return false;
        }

        var normalized = input.Replace('-', '+').Replace('_', '/');
        var remainder = normalized.Length % 4;
        if (remainder == 1)
        {
            return false;
        }

        if (remainder > 0)
        {
            normalized = normalized.PadRight(normalized.Length + (4 - remainder), '=');
        }

        try
        {
            bytes = Convert.FromBase64String(normalized);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static byte[] ComputeSignature(string payloadB64, string secretKey)
    {
        var keyBytes = Encoding.UTF8.GetBytes(secretKey);
        var dataBytes = Encoding.ASCII.GetBytes(payloadB64);
        return HMACSHA256.HashData(keyBytes, dataBytes);
    }
}
