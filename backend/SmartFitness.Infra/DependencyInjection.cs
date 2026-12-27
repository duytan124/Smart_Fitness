using System.Security.Cryptography;
using System.Text;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using SmartFitness.Core.Interfaces;
using SmartFitness.Core.Rules;
using SmartFitness.Infra.BackgroundJobs;
using SmartFitness.Infra.External;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using StackExchange.Redis;

namespace SmartFitness.Infra;

public static class DependencyInjection
{
    private const string DevFallbackJwtSecret = "dev-only-smart-fitness-insecure-key-change-me-32b!";
    private const string DevFallbackVnPayTmnCode = "VNPAYDEV01";
    private const string DevFallbackVnPayHashSecret = "DEV_ONLY_VNPAY_HASH_SECRET_PLACEHOLDER";

    public static bool IsHangfireEnabled(IConfiguration configuration, IHostEnvironment environment)
    {
        if (environment.IsEnvironment("Testing"))
        {
            return false;
        }

        return !bool.TryParse(configuration["Hangfire:Enabled"], out var enabled) || enabled;
    }

    public static JwtOptions ResolveJwtOptions(IConfiguration configuration, IHostEnvironment environment)
    {
        var issuer = configuration["Jwt:Issuer"];
        var audience = configuration["Jwt:Audience"];
        var secretKey = configuration["Jwt:SecretKey"];
        var accessTokenMinutes = int.TryParse(configuration["Jwt:AccessTokenMinutes"], out var minutes) && minutes > 0
            ? minutes
            : JwtOptions.DefaultAccessTokenMinutes;

        if (string.IsNullOrWhiteSpace(secretKey) ||
            Encoding.UTF8.GetByteCount(secretKey) < JwtOptions.MinimumSecretKeyBytes)
        {
            if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
            {
                secretKey = DevFallbackJwtSecret;
            }
            else
            {
                throw new InvalidOperationException(
                    "Jwt:SecretKey chưa được cấu hình hoặc ngắn hơn 32 bytes trong môi trường Production.");
            }
        }

        return new JwtOptions
        {
            Issuer = string.IsNullOrWhiteSpace(issuer) ? "SmartFitness.Api" : issuer,
            Audience = string.IsNullOrWhiteSpace(audience) ? "SmartFitness.Client" : audience,
            SecretKey = secretKey,
            AccessTokenMinutes = accessTokenMinutes
        };
    }

    public static VnPayOptions ResolveVnPayOptions(IConfiguration configuration, IHostEnvironment environment)
    {
        var section = configuration.GetSection(VnPayOptions.SectionName);
        var tmnCode = section["TmnCode"];
        var hashSecret = section["HashSecret"];
        var baseUrl = section["BaseUrl"];
        var queryUrl = section["QueryUrl"];
        var returnUrl = section["ReturnUrl"];
        var ipnUrl = section["IpnUrl"];

        var isDevOrTesting = environment.IsDevelopment() || environment.IsEnvironment("Testing");

        if (VnPayOptions.IsPlaceholderOrEmpty(tmnCode))
        {
            tmnCode = isDevOrTesting ? DevFallbackVnPayTmnCode : string.Empty;
        }

        if (VnPayOptions.IsPlaceholderOrEmpty(hashSecret))
        {
            hashSecret = isDevOrTesting ? DevFallbackVnPayHashSecret : string.Empty;
        }

        var resolvedBaseUrl = string.IsNullOrWhiteSpace(baseUrl)
            ? VnPayOptions.DefaultSandboxBaseUrl
            : baseUrl.Trim();
        var resolvedQueryUrl = queryUrl?.Trim();
        if (string.IsNullOrWhiteSpace(resolvedQueryUrl))
        {
            if (Uri.TryCreate(resolvedBaseUrl, UriKind.Absolute, out var baseUri))
            {
                resolvedQueryUrl = $"{baseUri.Scheme}://{baseUri.Authority}/merchant_webapi/api/transaction";
            }
            else
            {
                resolvedQueryUrl = VnPayOptions.DefaultSandboxQueryUrl;
            }
        }

        return new VnPayOptions
        {
            TmnCode = tmnCode!.Trim(),
            HashSecret = hashSecret!.Trim(),
            BaseUrl = resolvedBaseUrl,
            QueryUrl = resolvedQueryUrl,
            ReturnUrl = string.IsNullOrWhiteSpace(returnUrl) ? VnPayOptions.DefaultReturnUrl : returnUrl.Trim(),
            IpnUrl = string.IsNullOrWhiteSpace(ipnUrl) ? VnPayOptions.DefaultIpnUrl : ipnUrl.Trim()
        };
    }

    public static QrCheckinOptions ResolveQrCheckinOptions(
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var section = configuration.GetSection(QrCheckinOptions.SectionName);
        var secretKey = section["SecretKey"];
        var ttlSeconds = int.TryParse(section["TtlSeconds"], out var configuredTtl)
            ? DynamicQrSigner.NormalizeTtlSeconds(configuredTtl)
            : DynamicQrSigner.DefaultTtlSeconds;

        if (string.IsNullOrWhiteSpace(secretKey) ||
            Encoding.UTF8.GetByteCount(secretKey) < QrCheckinOptions.MinimumSecretKeyBytes)
        {
            // Tách miền khóa từ khóa JWT để không tái sử dụng nguyên văn vật liệu ký JWT.
            var jwtOptions = ResolveJwtOptions(configuration, environment);
            var derived = HMACSHA256.HashData(
                Encoding.UTF8.GetBytes(jwtOptions.SecretKey),
                Encoding.UTF8.GetBytes("smart-fitness:qr-checkin:v1"));
            secretKey = Convert.ToHexString(derived);
        }

        return new QrCheckinOptions
        {
            SecretKey = secretKey.Trim(),
            TtlSeconds = ttlSeconds
        };
    }

    public static AiServiceOptions ResolveAiServiceOptions(IConfiguration configuration)
    {
        var section = configuration.GetSection(AiServiceOptions.SectionName);
        var baseUrl = section["BaseUrl"];
        var internalApiKey = section["InternalApiKey"];
        var timeoutSeconds = int.TryParse(section["ExtractTimeoutSeconds"], out var configuredTimeout) && configuredTimeout > 0
            ? configuredTimeout
            : AiServiceOptions.DefaultExtractTimeoutSeconds;
        var dailyLimit = int.TryParse(section["DailyExtractLimitPerPt"], out var configuredLimit) && configuredLimit > 0
            ? configuredLimit
            : AiServiceOptions.DefaultDailyExtractLimitPerPt;

        return new AiServiceOptions
        {
            BaseUrl = string.IsNullOrWhiteSpace(baseUrl) ? AiServiceOptions.DefaultBaseUrl : baseUrl.Trim().TrimEnd('/'),
            InternalApiKey = internalApiKey?.Trim() ?? string.Empty,
            ExtractTimeoutSeconds = timeoutSeconds,
            DailyExtractLimitPerPt = dailyLimit
        };
    }

    public static AiKeyPoolOptions ResolveAiKeyPoolOptions(
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var section = configuration.GetSection(AiKeyPoolOptions.SectionName);
        var encryptionKey = section["EncryptionKey"];
        var cooldownSeconds = int.TryParse(section["CooldownSeconds"], out var configuredCooldown) && configuredCooldown > 0
            ? configuredCooldown
            : AiComplianceConstants.DefaultCooldownSeconds;
        var geminiModel = section["GeminiModel"];
        var timeoutSeconds = int.TryParse(section["RoadmapTimeoutSeconds"], out var configuredTimeout)
            && configuredTimeout is >= 15 and <= 20
            ? configuredTimeout
            : AiComplianceConstants.DefaultRoadmapTimeoutSeconds;

        if (AiKeyPoolOptions.IsPlaceholderOrEmpty(encryptionKey))
        {
            if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
            {
                // Tách miền khóa từ khóa JWT trong Dev/Testing để không dùng nguyên văn khóa ký JWT.
                var jwtOptions = ResolveJwtOptions(configuration, environment);
                var derived = HMACSHA256.HashData(
                    Encoding.UTF8.GetBytes(jwtOptions.SecretKey),
                    Encoding.UTF8.GetBytes("smart-fitness:ai-key-pool:v1"));
                encryptionKey = Convert.ToHexString(derived);
            }
            else
            {
                throw new InvalidOperationException(
                    "AiKeyPool:EncryptionKey chưa được cấu hình trong môi trường Production.");
            }
        }

        return new AiKeyPoolOptions
        {
            EncryptionKey = encryptionKey!.Trim(),
            CooldownSeconds = cooldownSeconds,
            GeminiModel = string.IsNullOrWhiteSpace(geminiModel)
                ? AiComplianceConstants.DefaultGeminiModel
                : geminiModel.Trim(),
            RoadmapTimeoutSeconds = timeoutSeconds
        };
    }

    public static EmailOptions ResolveEmailOptions(
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var section = configuration.GetSection(EmailOptions.SectionName);
        var provider = section["Provider"];
        var smtpHost = section["SmtpHost"];
        var smtpPort = int.TryParse(section["SmtpPort"], out var configuredPort) && configuredPort is > 0 and <= 65535
            ? configuredPort
            : EmailOptions.DefaultSmtpPort;
        var smtpUser = section["SmtpUser"];
        var smtpPass = section["SmtpPass"];
        var fromAddress = section["FromAddress"] ?? section["From"];
        var fromName = section["FromName"];
        var enableSsl = !bool.TryParse(section["EnableSsl"], out var parsedSsl) || parsedSsl;
        var timeoutSeconds = int.TryParse(section["TimeoutSeconds"], out var configuredTimeout)
            ? Math.Clamp(configuredTimeout, 3, 60)
            : EmailOptions.DefaultTimeoutSeconds;

        // Môi trường Testing luôn dùng ConsoleEmailSender để không gửi email thật ra ngoài khi chạy test tự động.
        var resolvedProvider = environment.IsEnvironment("Testing")
            ? EmailOptions.ProviderConsole
            : (string.IsNullOrWhiteSpace(provider) ? EmailOptions.ProviderConsole : provider.Trim());

        return new EmailOptions
        {
            Provider = resolvedProvider,
            SmtpHost = smtpHost?.Trim() ?? string.Empty,
            SmtpPort = smtpPort,
            SmtpUser = smtpUser?.Trim() ?? string.Empty,
            SmtpPass = smtpPass ?? string.Empty,
            FromAddress = fromAddress?.Trim() ?? string.Empty,
            FromName = string.IsNullOrWhiteSpace(fromName) ? EmailOptions.DefaultFromName : fromName.Trim(),
            EnableSsl = enableSsl,
            TimeoutSeconds = timeoutSeconds
        };
    }

    private const string DevFallbackPostgresConnection =
        "Host=localhost;Port=5432;Database=smart_fitness;Username=postgres;Password=password123";

    public static string ResolveDefaultConnectionString(
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var configured = configuration.GetConnectionString("DefaultConnection");
        var isDevOrTesting = environment.IsDevelopment() || environment.IsEnvironment("Testing");

        if (string.IsNullOrWhiteSpace(configured))
        {
            return isDevOrTesting
                ? DevFallbackPostgresConnection
                : throw new InvalidOperationException(
                    "ConnectionStrings:DefaultConnection chưa được cấu hình trong môi trường Production.");
        }

        if (configured.Contains("Password=CHANGE_ME", StringComparison.OrdinalIgnoreCase))
        {
            return isDevOrTesting
                ? configured.Replace("Password=CHANGE_ME", "Password=password123", StringComparison.OrdinalIgnoreCase)
                : throw new InvalidOperationException(
                    "ConnectionStrings:DefaultConnection vẫn chứa giá trị mẫu CHANGE_ME trong môi trường Production.");
        }

        return configured;
    }

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var connectionString = ResolveDefaultConnectionString(configuration, environment);

        if (!environment.IsEnvironment("Testing"))
        {
            services.AddDbContext<SmartFitnessDbContext>(options =>
                options.UseNpgsql(connectionString, npgsql =>
                    npgsql.MigrationsAssembly(typeof(SmartFitnessDbContext).Assembly.FullName)));
        }

        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var redisConnection = configuration.GetConnectionString("Redis") ?? "localhost:6379";
            var options = ConfigurationOptions.Parse(redisConnection);
            options.AbortOnConnectFail = false;
            options.ConnectRetry = 1;
            options.ConnectTimeout = 2000;
            return ConnectionMultiplexer.Connect(options);
        });

        if (IsHangfireEnabled(configuration, environment))
        {
            services.AddHangfire(config =>
                config.SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                    .UseSimpleAssemblyNameTypeSerializer()
                    .UseRecommendedSerializerSettings()
                    .UsePostgreSqlStorage(options => options.UseNpgsqlConnection(connectionString)));

            services.AddHangfireServer();
        }

        var jwtOptions = ResolveJwtOptions(configuration, environment);
        services.AddSingleton(jwtOptions);

        var vnPayOptions = ResolveVnPayOptions(configuration, environment);
        services.AddSingleton(vnPayOptions);

        var qrCheckinOptions = ResolveQrCheckinOptions(configuration, environment);
        services.AddSingleton(qrCheckinOptions);

        var aiServiceOptions = ResolveAiServiceOptions(configuration);
        services.AddSingleton(aiServiceOptions);

        var aiKeyPoolOptions = ResolveAiKeyPoolOptions(configuration, environment);
        services.AddSingleton(aiKeyPoolOptions);

        var emailOptions = ResolveEmailOptions(configuration, environment);
        services.AddSingleton(emailOptions);

        services.AddHttpClient(HttpVnPayQueryClient.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });

        services.AddHttpClient(HttpAiExtractClient.HttpClientName, client =>
        {
            // Kiểm soát timeout bằng CancellationTokenSource trong HttpAiExtractClient để trả đúng mã 504.
            client.Timeout = Timeout.InfiniteTimeSpan;
        });

        services.AddHttpClient(HttpAiRoadmapClient.HttpClientName, client =>
        {
            // Kiểm soát timeout 15-20s bằng CancellationTokenSource trong HttpAiRoadmapClient.
            client.Timeout = Timeout.InfiniteTimeSpan;
        });

        services.AddHttpClient(HttpAiChatClient.HttpClientName, client =>
        {
            // Kiểm soát timeout 20s bằng CancellationTokenSource trong HttpAiChatClient.
            client.Timeout = Timeout.InfiniteTimeSpan;
        });

        services.AddHttpClient(MemberPwaService.StravaHttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(15);
        });

        services.AddMemoryCache();
        services.AddSingleton(TimeProvider.System);

        services.AddScoped<IEventLogService, EventLogService>();
        services.AddScoped<IMemberPwaService, MemberPwaService>();
        services.AddScoped<ISubscriptionGateService, DatabaseSubscriptionGateService>();
        services.AddScoped<IPlanPromotionService, PlanPromotionService>();
        services.AddScoped<ISubscriptionQueryService, SubscriptionQueryService>();
        services.AddScoped<IOrderPaymentService, OrderPaymentService>();
        services.AddScoped<ICashPaymentService, CashPaymentService>();
        services.AddScoped<ISubscriptionActionService, SubscriptionActionService>();
        services.AddScoped<ICheckinService, CheckinService>();
        services.AddSingleton<ICheckinTokenStore, RedisCheckinTokenStore>();
        services.AddScoped<IPtAvailabilityService, PtAvailabilityService>();
        services.AddScoped<IPtBookingService, PtBookingService>();
        services.AddScoped<PtViolationService>();
        services.AddScoped<IPtViolationService>(sp => sp.GetRequiredService<PtViolationService>());
        services.AddScoped<IPtViolationRecorder>(sp => sp.GetRequiredService<PtViolationService>());
        services.AddScoped<IPayrollService, PayrollService>();
        services.AddScoped<IEquipmentService, EquipmentService>();
        services.AddScoped<IExerciseLibraryService, ExerciseLibraryService>();
        services.AddScoped<IAiExtractClient, HttpAiExtractClient>();
        services.AddScoped<IAiRoadmapClient, HttpAiRoadmapClient>();
        services.AddScoped<IAiChatClient, HttpAiChatClient>();
        services.AddScoped<IAiKeyPoolService, AiKeyPoolService>();
        services.AddScoped<IAiRoadmapService, AiRoadmapService>();
        services.AddScoped<IAiChatbotService, AiChatbotService>();
        services.TryAddSingleton<IChatRealtimeNotifier, NullChatRealtimeNotifier>();
        services.AddScoped<IDirectChatService, DirectChatService>();
        services.TryAddSingleton<INotificationRealtimeNotifier, NullNotificationRealtimeNotifier>();
        services.AddSingleton<IWebPushClient, VapidWebPushClient>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IChurnService, ChurnService>();
        services.AddScoped<IAdminDashboardService, AdminDashboardService>();
        services.AddScoped<MaintenanceBackgroundJobs>();
        services.AddScoped<IWorkoutPlanService, WorkoutPlanService>();
        services.AddScoped<IWorkoutSessionService, WorkoutSessionService>();
        services.AddScoped<INutritionService, NutritionService>();
        services.AddScoped<IMemberLockHook, PtBookingMemberLockHook>();
        services.AddScoped<ISubscriptionFreezeHook, PtBookingFreezeHook>();
        services.AddScoped<ISubscriptionFreezeHook, DirectChatFreezeHook>();
        services.AddScoped<IPtReassignmentHook, DirectChatPtReassignmentHook>();
        services.AddScoped<BookingBackgroundJobs>();
        services.AddScoped<IVnPayQueryClient, HttpVnPayQueryClient>();
        services.AddScoped<VnPayBackgroundJobs>();
        services.AddScoped<IUserLockCache, UserLockCache>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IMemberAccountService, MemberAccountService>();
        services.AddScoped<IStaffPtService, StaffPtService>();
        services.AddScoped<IMemberProfileService, MemberProfileService>();
        services.AddScoped<IMemberAccessGuard, MemberAccessGuard>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        if (emailOptions.UseSmtp())
        {
            services.AddSingleton<IEmailSender, SmtpEmailSender>();
        }
        else
        {
            services.AddSingleton<IEmailSender, ConsoleEmailSender>();
        }
        services.AddSingleton<IFileStorage, MinioFileStorage>();

        return services;
    }
}
