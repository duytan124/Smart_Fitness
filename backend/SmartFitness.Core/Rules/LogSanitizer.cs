using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;

namespace SmartFitness.Core.Rules;

public static class LogSanitizer
{
    public const string RedactedValue = "[REDACTED]";
    public const string UnparseableJson = """{"raw":"[UNPARSEABLE_REDACTED]"}""";

    private static readonly string[] SensitiveKeys =
    [
        "password",
        "passwordHash",
        "token",
        "refreshToken",
        "accessToken",
        "secret",
        "hashSecret",
        "apiKey",
        "vector",
        "biometric",
        "card",
        "cvv",
        "otp",
        "authorization"
    ];

    private static readonly string[] NormalizedSensitiveKeys =
        SensitiveKeys.Select(NormalizeKey).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    private const int MaxDepth = 64;

    public static string SanitizeJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return "{}";
        }

        try
        {
            var node = JsonNode.Parse(json);
            if (node is null)
            {
                return "{}";
            }

            SanitizeNode(node, 0);
            return node.ToJsonString(SerializerOptions);
        }
        catch (JsonException)
        {
            return UnparseableJson;
        }
    }

    public static string SanitizeObject(object? data)
    {
        if (data is null)
        {
            return "{}";
        }

        if (data is string rawString)
        {
            return SanitizeJson(rawString);
        }

        try
        {
            var node = JsonSerializer.SerializeToNode(data, SerializerOptions);
            if (node is null)
            {
                return "{}";
            }

            SanitizeNode(node, 0);
            return node.ToJsonString(SerializerOptions);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            return UnparseableJson;
        }
    }

    private static void SanitizeNode(JsonNode node, int depth)
    {
        if (depth >= MaxDepth)
        {
            return;
        }

        switch (node)
        {
            case JsonObject obj:
                var keys = obj.Select(kvp => kvp.Key).ToList();
                foreach (var key in keys)
                {
                    if (IsSensitiveKey(key))
                    {
                        obj[key] = JsonValue.Create(RedactedValue);
                        continue;
                    }

                    if (obj[key] is { } child)
                    {
                        SanitizeNode(child, depth + 1);
                    }
                }
                break;

            case JsonArray array:
                foreach (var item in array)
                {
                    if (item is not null)
                    {
                        SanitizeNode(item, depth + 1);
                    }
                }
                break;
        }
    }

    private static bool IsSensitiveKey(string key)
    {
        var normalized = NormalizeKey(key);
        foreach (var marker in NormalizedSensitiveKeys)
        {
            if (normalized.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string NormalizeKey(string key)
    {
        return key.Replace("_", string.Empty, StringComparison.Ordinal)
                  .Replace("-", string.Empty, StringComparison.Ordinal);
    }
}
