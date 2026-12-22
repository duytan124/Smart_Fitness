using System.Text.Json;
using SmartFitness.Core.Rules;
using Xunit;

namespace SmartFitness.Tests;

public class LogSanitizerTests
{
    [Fact]
    public void SanitizeJson_RedactsAllSensitiveKeysCaseInsensitive()
    {
        const string rawJson = """
        {
          "user": "nguyen.van.a",
          "password": "my-password",
          "PasswordHash": "$2a$11$secret",
          "token": "raw-token",
          "refreshToken": "refresh-123",
          "access_token": "access-456",
          "secret": "top-secret",
          "hashSecret": "vnp-hash",
          "API_KEY": "internal-key",
          "faceVector": [0.1, 0.2, 0.3],
          "biometricData": "base64-blob",
          "cardNumber": "9704000000000001",
          "cvv": "123",
          "otp": "654321",
          "Authorization": "Bearer abc.def.ghi",
          "role": "Member"
        }
        """;

        var sanitized = LogSanitizer.SanitizeJson(rawJson);
        using var doc = JsonDocument.Parse(sanitized);
        var root = doc.RootElement;

        Assert.Equal("nguyen.van.a", root.GetProperty("user").GetString());
        Assert.Equal("Member", root.GetProperty("role").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("password").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("PasswordHash").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("token").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("refreshToken").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("access_token").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("secret").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("hashSecret").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("API_KEY").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("faceVector").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("biometricData").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("cardNumber").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("cvv").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("otp").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("Authorization").GetString());
    }

    [Fact]
    public void SanitizeObject_RedactsNestedObjectsAndArrays()
    {
        var payload = new
        {
            Action = "checkin",
            Nested = new
            {
                Note = "Kiểm tra khuôn mặt",
                EmbeddingVector = new[] { 0.12f, 0.34f },
                Credentials = new
                {
                    Password = "super-secret-password",
                    AccessToken = "jwt-token-value"
                }
            },
            Items = new object[]
            {
                new { Name = "ok", Otp = "999999" },
                new { Name = "safe", ApiKey = "key-xyz" }
            }
        };

        var sanitized = LogSanitizer.SanitizeObject(payload);

        Assert.DoesNotContain("super-secret-password", sanitized);
        Assert.DoesNotContain("jwt-token-value", sanitized);
        Assert.DoesNotContain("999999", sanitized);
        Assert.DoesNotContain("key-xyz", sanitized);
        Assert.Contains("Kiểm tra khuôn mặt", sanitized);

        using var doc = JsonDocument.Parse(sanitized);
        var root = doc.RootElement;
        Assert.Equal("checkin", root.GetProperty("action").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("nested").GetProperty("embeddingVector").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("nested").GetProperty("credentials").GetProperty("password").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("nested").GetProperty("credentials").GetProperty("accessToken").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("items")[0].GetProperty("otp").GetString());
        Assert.Equal(LogSanitizer.RedactedValue, root.GetProperty("items")[1].GetProperty("apiKey").GetString());
    }

    [Theory]
    [InlineData("not valid json password=123")]
    [InlineData("{broken")]
    public void SanitizeJson_InvalidJson_ReturnsSafePlaceholderWithoutLeaking(string invalid)
    {
        var result = LogSanitizer.SanitizeJson(invalid);

        Assert.Equal(LogSanitizer.UnparseableJson, result);
        Assert.DoesNotContain("password=123", result);
        Assert.DoesNotContain("broken", result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void SanitizeJson_NullOrEmpty_ReturnsEmptyObject(string? input)
    {
        Assert.Equal("{}", LogSanitizer.SanitizeJson(input));
    }

    [Fact]
    public void SanitizeObject_RawJsonString_IsParsedAndRedacted()
    {
        var result = LogSanitizer.SanitizeObject("""{"password":"leak","ok":true}""");

        Assert.DoesNotContain("leak", result);
        using var doc = JsonDocument.Parse(result);
        Assert.Equal(LogSanitizer.RedactedValue, doc.RootElement.GetProperty("password").GetString());
        Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
    }
}
