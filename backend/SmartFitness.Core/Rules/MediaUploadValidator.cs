using SmartFitness.Core.Common;

namespace SmartFitness.Core.Rules;

public sealed record ValidatedVideoUpload(string Extension, string ContentType);
public sealed record ValidatedImageUpload(string Extension, string ContentType);

/// <summary>
/// Kiểm tra dung lượng, phần mở rộng và magic bytes của tệp media (video bài tập BR-07/TBD-04 và ảnh chat REQ-35) ở phía máy chủ.
/// </summary>
public static class MediaUploadValidator
{
    public const long MaxExerciseVideoBytes = 15L * 1024 * 1024;
    public const long MaxChatImageBytes = 5L * 1024 * 1024;

    private static ReadOnlySpan<byte> Mp4FtypBytes => "ftyp"u8;
    private static ReadOnlySpan<byte> WebmEbmlHeader => [0x1A, 0x45, 0xDF, 0xA3];
    private static ReadOnlySpan<byte> JpegHeader => [0xFF, 0xD8, 0xFF];
    private static ReadOnlySpan<byte> PngHeader => [0x89, 0x50, 0x4E, 0x47];
    private static ReadOnlySpan<byte> RiffHeader => "RIFF"u8;
    private static ReadOnlySpan<byte> WebpSignature => "WEBP"u8;

    public static ValidatedVideoUpload ValidateExerciseVideo(
        string? fileName,
        long fileSize,
        ReadOnlySpan<byte> headerBytes)
    {
        if (fileSize <= 0)
        {
            throw new DomainException(
                "INVALID_VIDEO_FILE",
                "Tệp video tải lên bị rỗng hoặc không hợp lệ.",
                400);
        }

        if (fileSize > MaxExerciseVideoBytes)
        {
            throw new DomainException(
                "FILE_TOO_LARGE",
                "Dung lượng video vượt quá giới hạn cho phép (tối đa 15 MB).",
                413);
        }

        var extension = Path.GetExtension((fileName ?? string.Empty).Trim()).ToLowerInvariant();
        if (extension == ".mp4")
        {
            if (headerBytes.Length < 12 || !headerBytes[4..8].SequenceEqual(Mp4FtypBytes))
            {
                throw new DomainException(
                    "INVALID_VIDEO_FILE",
                    "Nội dung tệp MP4 không hợp lệ (chữ ký định dạng không khớp).",
                    400);
            }

            return new ValidatedVideoUpload(".mp4", "video/mp4");
        }

        if (extension == ".webm")
        {
            if (headerBytes.Length < 4 || !headerBytes[..4].SequenceEqual(WebmEbmlHeader))
            {
                throw new DomainException(
                    "INVALID_VIDEO_FILE",
                    "Nội dung tệp WebM không hợp lệ (chữ ký định dạng không khớp).",
                    400);
            }

            return new ValidatedVideoUpload(".webm", "video/webm");
        }

        throw new DomainException(
            "INVALID_VIDEO_FILE",
            "Định dạng video không được hỗ trợ. Chỉ chấp nhận tệp .mp4 hoặc .webm.",
            400);
    }

    public static ValidatedImageUpload ValidateChatImage(
        string? fileName,
        long fileSize,
        ReadOnlySpan<byte> headerBytes)
    {
        if (fileSize <= 0)
        {
            throw new DomainException(
                "INVALID_IMAGE_FILE",
                "Tệp hình ảnh tải lên bị rỗng hoặc không hợp lệ.",
                400);
        }

        if (fileSize > MaxChatImageBytes)
        {
            throw new DomainException(
                "FILE_TOO_LARGE",
                "Dung lượng hình ảnh vượt quá giới hạn cho phép (tối đa 5 MB).",
                413);
        }

        var extension = Path.GetExtension((fileName ?? string.Empty).Trim()).ToLowerInvariant();
        if (extension is ".jpg" or ".jpeg")
        {
            if (headerBytes.Length < 3 || !headerBytes[..3].SequenceEqual(JpegHeader))
            {
                throw new DomainException(
                    "INVALID_IMAGE_FILE",
                    "Nội dung tệp JPEG không hợp lệ (chữ ký định dạng không khớp).",
                    400);
            }

            return new ValidatedImageUpload(".jpg", "image/jpeg");
        }

        if (extension == ".png")
        {
            if (headerBytes.Length < 4 || !headerBytes[..4].SequenceEqual(PngHeader))
            {
                throw new DomainException(
                    "INVALID_IMAGE_FILE",
                    "Nội dung tệp PNG không hợp lệ (chữ ký định dạng không khớp).",
                    400);
            }

            return new ValidatedImageUpload(".png", "image/png");
        }

        if (extension == ".webp")
        {
            if (headerBytes.Length < 12 ||
                !headerBytes[..4].SequenceEqual(RiffHeader) ||
                !headerBytes[8..12].SequenceEqual(WebpSignature))
            {
                throw new DomainException(
                    "INVALID_IMAGE_FILE",
                    "Nội dung tệp WebP không hợp lệ (chữ ký định dạng không khớp).",
                    400);
            }

            return new ValidatedImageUpload(".webp", "image/webp");
        }

        throw new DomainException(
            "INVALID_IMAGE_FILE",
            "Định dạng hình ảnh không được hỗ trợ. Chỉ chấp nhận tệp .jpg, .jpeg, .png hoặc .webp.",
            400);
    }
}
