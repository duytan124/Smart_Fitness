using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.DTOs.Ai;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.Services;

namespace SmartFitness.Infra.External;

public sealed class HttpAiRoadmapClient(
    IHttpClientFactory httpClientFactory,
    AiServiceOptions aiServiceOptions,
    AiKeyPoolOptions keyPoolOptions,
    ILogger<HttpAiRoadmapClient> logger) : IAiRoadmapClient
{
    public const string HttpClientName = "AiRoadmap";

    private static readonly JsonSerializerOptions SnakeCaseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true
    };

    private sealed record RawExerciseWire(
        string? ExerciseId,
        int Sets,
        string? Reps,
        int RestSeconds,
        string? Note);

    private sealed record RawWorkoutDayWire(
        int DayIndex,
        string? Focus,
        IReadOnlyList<RawExerciseWire>? Exercises);

    private sealed record RawMealSuggestionWire(
        string? MealType,
        string? FoodId,
        decimal Servings,
        string? Note);

    private sealed record RawRoadmapWire(
        string? Summary,
        IReadOnlyList<RawWorkoutDayWire>? WorkoutDays,
        IReadOnlyList<RawMealSuggestionWire>? MealSuggestions);

    public async Task<AiRoadmapClientResult> GenerateRoadmapAsync(
        AiRoadmapProxyRequest request,
        CancellationToken ct = default)
    {
        var timeoutSeconds = keyPoolOptions.RoadmapTimeoutSeconds is >= 15 and <= 20
            ? keyPoolOptions.RoadmapTimeoutSeconds
            : AiComplianceConstants.DefaultRoadmapTimeoutSeconds;

        var baseUrl = string.IsNullOrWhiteSpace(aiServiceOptions.BaseUrl)
            ? AiServiceOptions.DefaultBaseUrl
            : aiServiceOptions.BaseUrl.Trim().TrimEnd('/');

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/ai/roadmap")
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
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        try
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(httpRequest, timeoutCts.Token);
            var statusCode = (int)response.StatusCode;

            if (!response.IsSuccessStatusCode)
            {
                var errorMessage = await TryReadErrorMessageAsync(response, timeoutCts.Token);
                logger.LogWarning(
                    "Dịch vụ AI sinh lộ trình trả về mã HTTP {StatusCode}.",
                    statusCode);

                return new AiRoadmapClientResult(
                    Success: false,
                    StatusCode: statusCode,
                    Payload: null,
                    Error: errorMessage ?? $"Dịch vụ AI trả về mã HTTP {statusCode}.");
            }

            var parsed = await response.Content.ReadFromJsonAsync<RawRoadmapWire>(
                SnakeCaseOptions,
                timeoutCts.Token);

            if (parsed is null)
            {
                return new AiRoadmapClientResult(
                    Success: false,
                    StatusCode: 502,
                    Payload: null,
                    Error: "Phản hồi JSON từ dịch vụ AI bị rỗng.");
            }

            var mapped = new AiRoadmapRawPayload(
                Summary: (parsed.Summary ?? string.Empty).Trim(),
                WorkoutDays: (parsed.WorkoutDays ?? [])
                    .Select(day => new AiRoadmapRawWorkoutDay(
                        DayIndex: Math.Max(1, day.DayIndex),
                        Focus: string.IsNullOrWhiteSpace(day.Focus) ? "Toàn thân" : day.Focus.Trim(),
                        Exercises: (day.Exercises ?? [])
                            .Select(ex => new AiRoadmapRawExerciseItem(
                                ExerciseId: (ex.ExerciseId ?? string.Empty).Trim(),
                                Sets: ex.Sets,
                                Reps: (ex.Reps ?? string.Empty).Trim(),
                                RestSeconds: ex.RestSeconds,
                                Note: string.IsNullOrWhiteSpace(ex.Note) ? null : ex.Note.Trim()))
                            .ToList()))
                    .ToList(),
                MealSuggestions: (parsed.MealSuggestions ?? [])
                    .Select(meal => new AiRoadmapRawMealSuggestion(
                        MealType: (meal.MealType ?? string.Empty).Trim(),
                        FoodId: (meal.FoodId ?? string.Empty).Trim(),
                        Servings: meal.Servings,
                        Note: string.IsNullOrWhiteSpace(meal.Note) ? null : meal.Note.Trim()))
                    .ToList());

            return new AiRoadmapClientResult(
                Success: true,
                StatusCode: statusCode,
                Payload: mapped,
                Error: null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning(
                "Quá thời gian phản hồi từ dịch vụ AI sinh lộ trình ({TimeoutSeconds} giây).",
                timeoutSeconds);

            return new AiRoadmapClientResult(
                Success: false,
                StatusCode: 504,
                Payload: null,
                Error: "Quá thời gian phản hồi từ dịch vụ AI.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            logger.LogWarning(
                ex,
                "Lỗi kết nối hoặc giải mã phản hồi từ dịch vụ AI sinh lộ trình.");

            return new AiRoadmapClientResult(
                Success: false,
                StatusCode: 503,
                Payload: null,
                Error: "Không thể kết nối tới dịch vụ AI.");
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
