using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Hangfire;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using SmartFitness.Api.Hubs;
using SmartFitness.Api.Middlewares;
using SmartFitness.Api.Services;
using SmartFitness.Core.Common;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra;
using SmartFitness.Infra.BackgroundJobs;
using SmartFitness.Infra.Persistence;

LoadDotEnvFiles();

var builder = WebApplication.CreateBuilder(args);

var errorJsonOptions = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
};

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.Encoder = JavaScriptEncoder.Create(UnicodeRanges.All);
    });

builder.Services.AddOpenApi();
builder.Services.AddSignalR();

builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);
builder.Services.AddSingleton<IChatRealtimeNotifier, SignalRChatRealtimeNotifier>();
builder.Services.AddSingleton<INotificationRealtimeNotifier, SignalRNotificationRealtimeNotifier>();

var allowedOrigins = ResolveAllowedOrigins(builder.Configuration);
builder.Services.AddCors(options =>
{
    options.AddPolicy("DefaultCors", policy =>
    {
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod()
                  .AllowCredentials();
        }
    });
});

var jwtOptions = DependencyInjection.ResolveJwtOptions(builder.Configuration, builder.Environment);
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SecretKey));

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = true;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            RoleClaimType = ClaimTypes.Role,
            NameClaimType = ClaimTypes.Name
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                if (context.Response.HasStarted)
                {
                    return;
                }

                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json; charset=utf-8";
                var payload = new ApiErrorResponse(
                    "UNAUTHORIZED",
                    "Vui lòng đăng nhập để tiếp tục.",
                    context.HttpContext.TraceIdentifier);
                await context.Response.WriteAsync(JsonSerializer.Serialize(payload, errorJsonOptions));
            },
            OnForbidden = async context =>
            {
                if (context.Response.HasStarted)
                {
                    return;
                }

                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/json; charset=utf-8";
                var payload = new ApiErrorResponse(
                    "FORBIDDEN",
                    "Bạn không có quyền thực hiện thao tác này.",
                    context.HttpContext.TraceIdentifier);
                await context.Response.WriteAsync(JsonSerializer.Serialize(payload, errorJsonOptions));
            }
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy("AdminOnly", policy =>
        policy.RequireRole(nameof(UserRole.Admin)))
    .AddPolicy("StaffOrAdmin", policy =>
        policy.RequireRole(nameof(UserRole.Staff), nameof(UserRole.Admin)))
    .AddPolicy("PtOrAdmin", policy =>
        policy.RequireRole(nameof(UserRole.PT), nameof(UserRole.Admin)))
    .AddPolicy("MemberOnly", policy =>
        policy.RequireRole(nameof(UserRole.Member)));

var app = builder.Build();

app.UseMiddleware<VietnameseExceptionMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseCors("DefaultCors");
app.UseAuthentication();
app.UseMiddleware<AccountLockEnforcementMiddleware>();
app.UseAuthorization();

if (app.Environment.IsDevelopment() || args.Contains("--seed-admin", StringComparer.OrdinalIgnoreCase))
{
    try
    {
        await DevAdminSeeder.SeedAsync(app.Services, app.Logger);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(
            ex,
            "Không thể khởi tạo tài khoản quản trị viên mẫu khi khởi động (bỏ qua nếu CSDL chưa sẵn sàng).");
    }
}

if (args.Contains("--seed", StringComparer.OrdinalIgnoreCase))
{
    try
    {
        await CoreCatalogSeeder.SeedAsync(app.Services, app.Logger);
        await KnowledgeCatalogSeeder.SeedAsync(app.Services, app.Logger);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(
            ex,
            "Không thể khởi tạo dữ liệu danh mục lõi hoặc kho tri thức RAG khi khởi động (bỏ qua nếu CSDL chưa sẵn sàng).");
    }
}

if (args.Contains("--seed-demo", StringComparer.OrdinalIgnoreCase))
{
    try
    {
        await DemoScenarioSeeder.SeedAsync(app.Services, app.Logger);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(
            ex,
            "Không thể khởi tạo dữ liệu kịch bản demo khi khởi động (bỏ qua nếu CSDL chưa sẵn sàng).");
    }
}

if (args.Contains("--seed-perf", StringComparer.OrdinalIgnoreCase))
{
    try
    {
        await PerfBenchmarkSeeder.SeedAsync(app.Services, app.Logger);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(
            ex,
            "Không thể khởi tạo dữ liệu kiểm thử hiệu năng (perf) khi khởi động (bỏ qua nếu CSDL chưa sẵn sàng).");
    }
}

if (DependencyInjection.IsHangfireEnabled(app.Configuration, app.Environment))
{
    app.UseHangfireDashboard("/hangfire", new DashboardOptions
    {
        Authorization = [new HangfireDashboardAuthorizationFilter(app.Environment.IsDevelopment())]
    });

    try
    {
        var recurringJobManager = app.Services.GetRequiredService<IRecurringJobManager>();
        recurringJobManager.AddOrUpdate<VnPayBackgroundJobs>(
            "ExpirePendingInvoicesJob",
            job => job.ExpirePendingInvoicesAsync(CancellationToken.None),
            "*/5 * * * *");
        recurringJobManager.AddOrUpdate<VnPayBackgroundJobs>(
            "VnPayQueryDrJob",
            job => job.QueryPendingVnPayOrdersAsync(CancellationToken.None),
            "*/5 * * * *");
        recurringJobManager.AddOrUpdate<BookingBackgroundJobs>(
            "ExpireUnapprovedBookingsJob",
            job => job.ExpireUnapprovedBookingsAsync(CancellationToken.None),
            "*/10 * * * *");
        var vnJobOptions = new RecurringJobOptions { TimeZone = VietnamTime.TimeZone };
        recurringJobManager.AddOrUpdate<BookingBackgroundJobs>(
            "AutoCompleteBookings24hJob",
            job => job.AutoCompleteBookings24hAsync(CancellationToken.None),
            "*/10 * * * *");
        recurringJobManager.AddOrUpdate<MaintenanceBackgroundJobs>(
            "PtRemindersJob",
            job => job.SendPtRemindersAsync(CancellationToken.None),
            "*/15 * * * *",
            vnJobOptions);
        recurringJobManager.AddOrUpdate<MaintenanceBackgroundJobs>(
            "ExpiringSubscriptionRemindersJob",
            job => job.SendExpiringSubscriptionRemindersAsync(CancellationToken.None),
            "0 8 * * *",
            vnJobOptions);
        recurringJobManager.AddOrUpdate<MaintenanceBackgroundJobs>(
            "SubscriptionLifecycleDailyJob",
            job => job.RunSubscriptionLifecycleDailyAsync(CancellationToken.None),
            "5 0 * * *",
            vnJobOptions);
        recurringJobManager.AddOrUpdate<MaintenanceBackgroundJobs>(
            "NotificationCleanupJob",
            job => job.CleanupNotificationsAsync(CancellationToken.None),
            "0 3 * * *",
            vnJobOptions);
        recurringJobManager.AddOrUpdate<MaintenanceBackgroundJobs>(
            "WaterRemindersJob",
            job => job.SendWaterRemindersAsync(CancellationToken.None),
            "*/30 * * * *",
            vnJobOptions);
        recurringJobManager.AddOrUpdate<IChurnService>(
            "ChurnRuleDailyJob",
            job => job.RunDailyRuleAssessmentAsync(null, CancellationToken.None),
            "0 6 * * *",
            vnJobOptions);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(
            ex,
            "Không thể đăng ký tác vụ nền VNPay trên Hangfire khi khởi động (bỏ qua nếu CSDL chưa sẵn sàng).");
    }
}

app.MapControllers();
app.MapHub<SystemHub>("/hubs/system");
app.MapHub<ChatHub>("/hubs/chat");
app.MapHub<NotificationsHub>("/hubs/notifications");

app.Run();

static string[] ResolveAllowedOrigins(IConfiguration configuration)
{
    var section = configuration.GetSection("Cors:AllowedOrigins");
    var raw = section.Value;
    if (!string.IsNullOrWhiteSpace(raw))
    {
        return raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    var arrayOrigins = section.Get<string[]>();
    if (arrayOrigins is { Length: > 0 })
    {
        return arrayOrigins
            .Select(origin => origin.Trim())
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    return [];
}

static void LoadDotEnvFiles()
{
    var currentDir = Directory.GetCurrentDirectory();
    var candidates = new[]
    {
        Path.Combine(currentDir, "backend", ".env"),
        Path.Combine(currentDir, ".env"),
        Path.Combine(AppContext.BaseDirectory, ".env")
    };

    foreach (var filePath in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
    {
        if (!File.Exists(filePath))
        {
            continue;
        }

        foreach (var rawLine in File.ReadAllLines(filePath))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var separatorIndex = line.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = line[..separatorIndex].Trim();
            var value = line[(separatorIndex + 1)..].Trim();
            if (value.Length >= 2 &&
                ((value.StartsWith('"') && value.EndsWith('"')) ||
                 (value.StartsWith('\'') && value.EndsWith('\''))))
            {
                value = value[1..^1];
            }

            if (!string.IsNullOrEmpty(key) && Environment.GetEnvironmentVariable(key) is null)
            {
                Environment.SetEnvironmentVariable(key, value);
            }
        }
    }
}

public partial class Program { }
