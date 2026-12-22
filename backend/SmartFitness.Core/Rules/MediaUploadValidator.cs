using SmartFitness.Core.Common;

namespace SmartFitness.Core.Rules;

public sealed record ValidatedVideoUpload(string Extension, string ContentType);

/// <summary>
/// Kiểm tra dung lượng, phần mở rộng và magic bytes của video bài tập ở phía máy chủ (BR-07, TBD-04).
/// </summary>
public static class MediaUploadValidator
{
    public const long MaxExerciseVideoBytes = 15L * 1024 * 1024;

    private static ReadOnlySpan<byte> Mp4FtypBytes => "ftyp"u8;
    private static ReadOnlySpan<byte> WebmEbmlHeader => [0x1A, 0x45, 0xDF, 0xA3];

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
}
