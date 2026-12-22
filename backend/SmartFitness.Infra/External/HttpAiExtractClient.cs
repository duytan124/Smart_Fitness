using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Common;
using SmartFitness.Core.DTOs.Workout;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.Services;

namespace SmartFitness.Infra.External;

public sealed class HttpAiExtractClient(
    IHttpClientFactory httpClientFactory,
    AiServiceOptions options,
    ILogger<HttpAiExtractClient> logger) : IAiExtractClient
{
    public const string HttpClientName = "AiService";

    private static readonly JsonSerializerOptions SnakeCaseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    private sealed record AiExtractCatalogPayload(string Id, string Name, string Code);

    private sealed record AiExtractRequestPayload(
        string Filename,
        string ContentBase64,
        IReadOnlyList<AiExtractCatalogPayload> Catalog);

    private sealed record AiExtractedItemPayload(
        int DayIndex,
        int OrderIndex,
        string RawName,
        int Sets,
        string Reps,
        int RestSeconds,
        string? Note,
        string? MatchedExerciseId,
        string? MatchedExerciseName,
        double Confidence);

    private sealed record AiExtractResponsePayload(
        string Filename,
        int TotalItems,
        IReadOnlyList<AiExtractedItemPayload> Items);

    public async Task<IReadOnlyList<AiExtractedWorkoutItemDto>> ExtractAsync(
        string fileName,
        byte[] fileBytes,
        IReadOnlyList<AiExtractCatalogItem> catalog,
        CancellationToken ct = default)
    {
        var timeoutSeconds = options.ExtractTimeoutSeconds > 0
            ? options.ExtractTimeoutSeconds
            : AiServiceOptions.DefaultExtractTimeoutSeconds;

        var baseUrl = string.IsNullOrWhiteSpace(options.BaseUrl)
            ? AiServiceOptions.DefaultBaseUrl
            : options.BaseUrl.Trim().TrimEnd('/');

        var payload = new AiExtractRequestPayload(
            Filename: fileName,
            ContentBase64: Convert.ToBase64String(fileBytes),
            Catalog: catalog
                .Select(item => new AiExtractCatalogPayload(
                    item.Id.ToString(),
                    item.Name,
                    item.Code))
                .ToList());

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/extract")
        {
            Content = JsonContent.Create(payload, options: SnakeCaseOptions)
        };

        if (!AiServiceOptions.IsPlaceholderOrEmpty(options.InternalApiKey))
        {
            request.Headers.TryAddWithoutValidation("X-Internal-Key", options.InternalApiKey.Trim());
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        try
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(request, timeoutCts.Token);

            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                var serverMessage = await TryReadErrorMessageAsync(response, timeoutCts.Token);
                throw new DomainException(
                    "INVALID_EXTRACT_FILE",
                    serverMessage ?? "Tệp giáo án không hợp lệ hoặc không thể đọc nội dung.",
                    400);
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "Dịch vụ AI bóc tách giáo án trả về mã HTTP {StatusCode}.",
                    (int)response.StatusCode);

                throw new DomainException(
                    "AI_SERVICE_UNAVAILABLE",
                    "Dịch vụ AI bóc tách giáo án tạm thời không khả dụng. Vui lòng thử lại hoặc nhập tay.",
                    503);
            }

            var parsed = await response.Content.ReadFromJsonAsync<AiExtractResponsePayload>(
                SnakeCaseOptions,
                timeoutCts.Token);

            if (parsed?.Items is null)
            {
                throw new DomainException(
                    "AI_SERVICE_UNAVAILABLE",
                    "Phản hồi từ dịch vụ AI không hợp lệ. Vui lòng thử lại sau.",
                    503);
            }

            return parsed.Items.Select(item => new AiExtractedWorkoutItemDto(
                DayIndex: Math.Max(1, item.DayIndex),
                OrderIndex: Math.Max(1, item.OrderIndex),
                RawName: item.RawName,
                Sets: Math.Max(1, item.Sets),
                Reps: string.IsNullOrWhiteSpace(item.Reps) ? "10" : item.Reps.Trim(),
                RestSeconds: Math.Max(0, item.RestSeconds),
                Note: string.IsNullOrWhiteSpace(item.Note) ? null : item.Note.Trim(),
                MatchedExerciseId: Guid.TryParse(item.MatchedExerciseId, out var matchedId)
                    ? matchedId
                    : null,
                MatchedExerciseName: string.IsNullOrWhiteSpace(item.MatchedExerciseName)
                    ? null
                    : item.MatchedExerciseName.Trim(),
                Confidence: Math.Round(Math.Clamp(item.Confidence, 0, 1), 3)))
                .ToList();
        }
        catch (DomainException)
        {
            throw;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            logger.LogWarning(
                ex,
                "Quá thời gian bóc tách giáo án ({TimeoutSeconds} giây) cho tệp {FileName}.",
                timeoutSeconds,
                fileName);

            throw new DomainException(
                "AI_EXTRACT_TIMEOUT",
                $"Quá thời gian bóc tách giáo án ({timeoutSeconds} giây). Vui lòng thử lại hoặc nhập tay.",
                504,
                ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            logger.LogWarning(
                ex,
                "Lỗi kết nối tới dịch vụ AI bóc tách giáo án cho tệp {FileName}.",
                fileName);

            throw new DomainException(
                "AI_SERVICE_UNAVAILABLE",
                "Dịch vụ AI bóc tách giáo án tạm thời không khả dụng. Vui lòng thử lại hoặc nhập tay.",
                503,
                ex);
        }
    }

    private static async Task<string?> TryReadErrorMessageAsync(
        HttpResponseMessage response,
        CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (string.IsNullOrWhiteSpace(body))
            {
                return null;
            }

            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("message", out var msg) &&
                msg.ValueKind == JsonValueKind.String)
            {
                return msg.GetString();
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
