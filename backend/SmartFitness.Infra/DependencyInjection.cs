using System.Text;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SmartFitness.Core.Interfaces;
using SmartFitness.Infra.External;
using SmartFitness.Infra.Persistence;
using SmartFitness.Infra.Services;
using StackExchange.Redis;

namespace SmartFitness.Infra;

public static class DependencyInjection
{
    private const string DevFallbackJwtSecret = "dev-only-smart-fitness-insecure-key-change-me-32b!";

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

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Host=localhost;Port=5432;Database=smart_fitness;Username=postgres;Password=password123";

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

        services.AddMemoryCache();

        services.AddScoped<IEventLogService, EventLogService>();
        services.AddScoped<ISubscriptionGateService, DatabaseSubscriptionGateService>();
        services.AddScoped<IPlanPromotionService, PlanPromotionService>();
        services.AddScoped<ISubscriptionQueryService, SubscriptionQueryService>();
        services.AddScoped<IUserLockCache, UserLockCache>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IMemberAccountService, MemberAccountService>();
        services.AddScoped<IStaffPtService, StaffPtService>();
        services.AddScoped<IMemberProfileService, MemberProfileService>();
        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddSingleton<IEmailSender, ConsoleEmailSender>();
        services.AddSingleton<IFileStorage, MinioFileStorage>();

        return services;
    }
}
