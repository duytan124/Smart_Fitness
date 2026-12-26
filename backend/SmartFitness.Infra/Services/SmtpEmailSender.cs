using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Common;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Infra.Services;

/// <summary>
/// Gửi email thật qua giao thức SMTP (STARTTLS/SSL) sử dụng cấu hình từ EmailOptions.
/// </summary>
public sealed partial class SmtpEmailSender(
    EmailOptions options,
    ILogger<SmtpEmailSender> logger) : IEmailSender
{
    [GeneratedRegex(@"\b(\d{6})\b")]
    private static partial Regex SixDigitOtpRegex();

    public async Task SendAsync(
        string to,
        string subject,
        string body,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(to) || !MailAddress.TryCreate(to.Trim(), out var recipientAddress))
        {
            logger.LogWarning(
                "Bỏ qua gửi email SMTP vì địa chỉ người nhận không phải email hợp lệ.");
            return;
        }

        var fromAddressRaw = options.ResolveFromAddress();
        if (!options.IsSmtpConfigured() || !MailAddress.TryCreate(fromAddressRaw, out _))
        {
            throw new DomainException(
                "EMAIL_NOT_CONFIGURED",
                "Hệ thống chưa cấu hình đầy đủ thông số SMTP để gửi email.",
                500);
        }

        var safeSubject = SanitizeHeaderValue(subject);
        var safeBody = body ?? string.Empty;
        var senderDisplayName = string.IsNullOrWhiteSpace(options.FromName)
            ? EmailOptions.DefaultFromName
            : SanitizeHeaderValue(options.FromName);

        using var message = BuildMailMessage(
            fromAddressRaw,
            senderDisplayName,
            recipientAddress,
            safeSubject,
            safeBody);

        using var client = new SmtpClient(options.SmtpHost.Trim(), options.SmtpPort)
        {
            DeliveryMethod = SmtpDeliveryMethod.Network,
            UseDefaultCredentials = false,
            Credentials = new NetworkCredential(options.SmtpUser.Trim(), options.SmtpPass),
            EnableSsl = options.EnableSsl,
            Timeout = Math.Clamp(options.TimeoutSeconds, 3, 60) * 1000
        };

        try
        {
            await client.SendMailAsync(message, ct);
            logger.LogInformation(
                "Đã gửi email SMTP tới {Recipient} với tiêu đề \"{Subject}\".",
                recipientAddress.Address,
                safeSubject);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Gửi email SMTP tới {Recipient} thất bại (Host={Host}, Port={Port}).",
                recipientAddress.Address,
                options.SmtpHost,
                options.SmtpPort);

            throw new DomainException(
                "EMAIL_SEND_FAILED",
                "Không thể gửi email xác thực lúc này. Vui lòng thử lại sau.",
                502);
        }
    }

    public static string BuildHtmlBody(string subject, string plainBody)
    {
        var encodedSubject = WebUtility.HtmlEncode(subject);
        var otpMatch = SixDigitOtpRegex().Match(plainBody);
        var otpBlock = otpMatch.Success
            ? $"""
               <div style="margin:20px 0;padding:16px 20px;border-radius:12px;background:#f4f9e2;border:1px solid #cbe47a;text-align:center;">
                 <div style="font-size:12px;font-weight:700;letter-spacing:1.2px;text-transform:uppercase;color:#476a0b;margin-bottom:6px;">Mã xác thực OTP</div>
                 <div style="font-family:'Courier New',Courier,monospace;font-size:32px;font-weight:800;letter-spacing:8px;color:#0f172a;">{WebUtility.HtmlEncode(otpMatch.Groups[1].Value)}</div>
               </div>
               """
            : string.Empty;

        var paragraphs = plainBody
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.None)
            .Select(line =>
            {
                var trimmed = line.Trim();
                return trimmed.Length == 0
                    ? "<div style=\"height:8px;\"></div>"
                    : $"<p style=\"margin:0 0 8px 0;font-size:14px;line-height:1.6;color:#334155;\">{WebUtility.HtmlEncode(trimmed)}</p>";
            });

        return $"""
                <!DOCTYPE html>
                <html lang="vi">
                <head>
                  <meta charset="utf-8" />
                  <meta name="viewport" content="width=device-width,initial-scale=1.0" />
                  <title>{encodedSubject}</title>
                </head>
                <body style="margin:0;padding:24px 12px;background:#f1f5f9;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Arial,sans-serif;">
                  <div style="max-width:520px;margin:0 auto;background:#ffffff;border-radius:16px;border:1px solid #e2e8f0;overflow:hidden;">
                    <div style="padding:18px 24px;background:#0b0e11;color:#ffffff;">
                      <span style="display:inline-block;font-size:16px;font-weight:800;letter-spacing:0.3px;color:#c8f135;">Smart Fitness</span>
                    </div>
                    <div style="padding:24px;">
                      <h2 style="margin:0 0 14px 0;font-size:18px;line-height:1.35;color:#0f172a;">{encodedSubject}</h2>
                      {otpBlock}
                      {string.Join("\n", paragraphs)}
                    </div>
                    <div style="padding:14px 24px;background:#f8fafc;border-top:1px solid #e2e8f0;font-size:12px;color:#64748b;">
                      Nếu bạn không yêu cầu đặt lại mật khẩu, vui lòng bỏ qua email này.
                    </div>
                  </div>
                </body>
                </html>
                """;
    }

    public static MailMessage BuildMailMessage(
        string fromAddressRaw,
        string senderDisplayName,
        MailAddress recipientAddress,
        string safeSubject,
        string safeBody)
    {
        var fromAddress = new MailAddress(fromAddressRaw, senderDisplayName, Encoding.UTF8);
        var message = new MailMessage
        {
            From = fromAddress,
            Subject = safeSubject,
            SubjectEncoding = Encoding.UTF8
        };
        message.To.Add(recipientAddress);
        message.ReplyToList.Add(fromAddress);

        // RFC 5322 Message-ID giúp bộ lọc Gmail nhận diện thư hợp lệ thay vì chuyển vào Spam.
        var host = string.IsNullOrWhiteSpace(fromAddress.Host) ? "smartfitness.local" : fromAddress.Host;
        message.Headers.Add("Message-ID", $"<{Guid.NewGuid():N}@{host}>");

        // Không gán đồng thời message.Body để tránh sinh 2 phần text/plain trùng lặp trong multipart/alternative.
        var plainView = AlternateView.CreateAlternateViewFromString(
            safeBody,
            Encoding.UTF8,
            MediaTypeNames.Text.Plain);
        var htmlView = AlternateView.CreateAlternateViewFromString(
            BuildHtmlBody(safeSubject, safeBody),
            Encoding.UTF8,
            MediaTypeNames.Text.Html);
        message.AlternateViews.Add(plainView);
        message.AlternateViews.Add(htmlView);

        return message;
    }

    private static string SanitizeHeaderValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return value
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Trim();
    }
}
