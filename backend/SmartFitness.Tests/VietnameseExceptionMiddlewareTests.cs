using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using SmartFitness.Api.Middlewares;
using SmartFitness.Core.Common;
using Xunit;

namespace SmartFitness.Tests;

public class VietnameseExceptionMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_DomainException_PreservesStatusCodeCodeAndVietnameseMessage()
    {
        var middleware = new VietnameseExceptionMiddleware(
            _ => throw new DomainException("SLOT_FULL", "Khung giờ này đã đủ số lượng học viên.", 409),
            NullLogger<VietnameseExceptionMiddleware>.Instance);

        var httpContext = new DefaultHttpContext
        {
            TraceIdentifier = "trace-domain-001"
        };
        httpContext.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(httpContext);

        Assert.Equal(StatusCodes.Status409Conflict, httpContext.Response.StatusCode);
        Assert.StartsWith("application/json", httpContext.Response.ContentType);

        httpContext.Response.Body.Position = 0;
        var body = await new StreamReader(httpContext.Response.Body).ReadToEndAsync();
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;

        Assert.Equal("SLOT_FULL", root.GetProperty("code").GetString());
        Assert.Equal("Khung giờ này đã đủ số lượng học viên.", root.GetProperty("message").GetString());
        Assert.Equal("trace-domain-001", root.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task InvokeAsync_UnhandledException_Returns500GenericVietnameseErrorWithoutStackTrace()
    {
        var middleware = new VietnameseExceptionMiddleware(
            _ => throw new InvalidOperationException("Sensitive SQL password=supersecret stack detail"),
            NullLogger<VietnameseExceptionMiddleware>.Instance);

        var httpContext = new DefaultHttpContext
        {
            TraceIdentifier = "trace-500-xyz"
        };
        httpContext.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(httpContext);

        Assert.Equal(StatusCodes.Status500InternalServerError, httpContext.Response.StatusCode);
        Assert.StartsWith("application/json", httpContext.Response.ContentType);

        httpContext.Response.Body.Position = 0;
        var body = await new StreamReader(httpContext.Response.Body).ReadToEndAsync();

        Assert.DoesNotContain("Sensitive SQL", body);
        Assert.DoesNotContain("supersecret", body);
        Assert.DoesNotContain("InvalidOperationException", body);
        Assert.DoesNotContain("at SmartFitness", body);

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        Assert.Equal("INTERNAL_SERVER_ERROR", root.GetProperty("code").GetString());
        Assert.Equal("Đã xảy ra lỗi hệ thống. Vui lòng thử lại sau.", root.GetProperty("message").GetString());
        Assert.Equal("trace-500-xyz", root.GetProperty("traceId").GetString());
    }
}
