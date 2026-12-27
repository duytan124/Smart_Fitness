using SmartFitness.Core.Interfaces;

namespace SmartFitness.Infra.External;

/// <summary>
/// Chuẩn hóa khóa đối tượng MinIO và tái ký URL đọc tạm thời mỗi khi trả DTO,
/// tránh tình trạng URL presigned hết hạn sau 7 ngày hoặc lưu chữ ký cũ trong DB.
/// </summary>
internal static class StorageUrlResolver
{
    private static readonly string[] KnownKeyPrefixes =
    [
        "exercises/",
        "chat-images/",
        "meal-photos/"
    ];

    public static async Task<string?> ResolveMediaUrlAsync(
        IFileStorage fileStorage,
        string? rawUrlOrKey,
        TimeSpan expiry,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawUrlOrKey))
        {
            return null;
        }

        var trimmed = rawUrlOrKey.Trim();
        var objectKey = TryExtractManagedObjectKey(trimmed);
        if (objectKey is null)
        {
            return trimmed;
        }

        try
        {
            var signedUrl = await fileStorage.GetUrlAsync(objectKey, expiry, ct);
            return string.IsNullOrWhiteSpace(signedUrl) ? trimmed : signedUrl;
        }
        catch
        {
            return trimmed;
        }
    }

    public static string? TryExtractManagedObjectKey(string? rawUrlOrKey)
    {
        if (string.IsNullOrWhiteSpace(rawUrlOrKey))
        {
            return null;
        }

        var trimmed = rawUrlOrKey.Trim().TrimStart('/');

        foreach (var prefix in KnownKeyPrefixes)
        {
            if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var queryIdx = trimmed.IndexOf('?', StringComparison.Ordinal);
                return queryIdx >= 0 ? trimmed[..queryIdx] : trimmed;
            }
        }

        if (!Uri.TryCreate(rawUrlOrKey.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return null;
        }

        // Chỉ coi là presigned/object URL của hệ thống khi chứa một trong các tiền tố đối tượng được quản lý
        // và không phải static CDN seed URL (/media/...) hoặc custom external URL của quản trị viên.
        var path = uri.AbsolutePath.TrimStart('/');
        var hasPresignQuery = uri.Query.Contains("X-Amz-", StringComparison.OrdinalIgnoreCase)
            || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || uri.Host.Equals("minio", StringComparison.OrdinalIgnoreCase)
            || uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase);

        if (!hasPresignQuery)
        {
            return null;
        }

        foreach (var prefix in KnownKeyPrefixes)
        {
            var idx = path.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                return path[idx..];
            }
        }

        return null;
    }

    public static bool IsSafeChatImageInput(string trimmed)
    {
        if (trimmed.StartsWith('/') && !trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return true;
        }

        return TryExtractManagedObjectKey(trimmed) is not null;
    }
}
