using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.DTOs.Ai;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Services;

namespace SmartFitness.Infra.External;

public sealed class HttpAiChatClient(
    IHttpClientFactory httpClientFactory,
    AiServiceOptions aiServiceOptions,
    ILogger<HttpAiChatClient> logger) : IAiChatClient
{
    public const string HttpClientName = "AiChat";

    private static readonly JsonSerializerOptions SnakeCaseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    private sealed record RawChatWire(
        string? Answer,
        IReadOnlyList<string>? MatchedDocTitles,
        bool IsFallback,
        bool IsMedicalRefusal);

    public async Task<AiChatClientResult> AskAsync(
        AiChatProxyRequest request,
        CancellationToken ct = default)
    {
        var baseUrl = string.IsNullOrWhiteSpace(aiServiceOptions.BaseUrl)
            ? AiServiceOptions.DefaultBaseUrl
            : aiServiceOptions.BaseUrl.Trim().TrimEnd('/');

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/ai/chat")
        {
            Content = JsonContent.Create(request, options: SnakeCaseOptions)
        };

        if (!AiServiceOptions.IsPlaceholderOrEmpty(aiServiceOptions.InternalApiKey))
        {
            httpRequest.Headers.TryAddWithoutValidation(
                "X-Internal-Key",
                aiServiceOptions.InternalApiKey.Trim());
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(AiComplianceConstants.DefaultChatTimeoutSeconds));

        try
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(httpRequest, timeoutCts.Token);
            var statusCode = (int)response.StatusCode;

            if (!response.IsSuccessStatusCode)
            {
                var errorMessage = await TryReadErrorMessageAsync(response, timeoutCts.Token);
                logger.LogWarning(
                    "Dịch vụ AI chatbot trả về mã HTTP {StatusCode}.",
                    statusCode);

                return new AiChatClientResult(
                    Success: false,
                    StatusCode: statusCode,
                    Payload: null,
                    Error: errorMessage ?? $"Dịch vụ AI trả về mã HTTP {statusCode}.");
            }

            var parsed = await response.Content.ReadFromJsonAsync<RawChatWire>(
                SnakeCaseOptions,
                timeoutCts.Token);

            if (parsed is null || string.IsNullOrWhiteSpace(parsed.Answer))
            {
                return new AiChatClientResult(
                    Success: false,
                    StatusCode: 502,
                    Payload: null,
                    Error: "Phản hồi JSON từ dịch vụ AI chatbot bị rỗng.");
            }

            var titles = (parsed.MatchedDocTitles ?? [])
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new AiChatClientResult(
                Success: true,
                StatusCode: statusCode,
                Payload: new AiChatRawPayload(
                    Answer: parsed.Answer.Trim(),
                    MatchedDocTitles: titles,
                    IsFallback: parsed.IsFallback,
                    IsMedicalRefusal: parsed.IsMedicalRefusal),
                Error: null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning(
                "Quá thời gian phản hồi từ dịch vụ AI chatbot ({TimeoutSeconds} giây).",
                AiComplianceConstants.DefaultChatTimeoutSeconds);

            return new AiChatClientResult(
                Success: false,
                StatusCode: 504,
                Payload: null,
                Error: "Quá thời gian phản hồi từ dịch vụ AI chatbot.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            logger.LogWarning(
                ex,
                "Lỗi kết nối hoặc giải mã phản hồi từ dịch vụ AI chatbot.");

            return new AiChatClientResult(
                Success: false,
                StatusCode: 503,
                Payload: null,
                Error: "Không thể kết nối tới dịch vụ AI chatbot.");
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
            if (doc.RootElement.TryGetProperty("message", out var message) &&
                message.ValueKind == JsonValueKind.String)
            {
                return message.GetString();
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
