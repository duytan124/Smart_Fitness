using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SmartFitness.Core.Common;
using SmartFitness.Core.Entities;
using SmartFitness.Core.Enums;
using SmartFitness.Core.Rules;
using SmartFitness.Infra;
using Xunit;

namespace SmartFitness.Tests;

public class SmokeTests
{
    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "SmartFitness.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
    public void TestSuite_ShouldExecuteSuccessfully()
    {
        Assert.True(true);
    }

    [Fact]
    public void ResolveDefaultConnectionString_ReplacesChangeMeInDev_AndThrowsInProduction()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] =
                    "Host=localhost;Port=5432;Database=smart_fitness;Username=postgres;Password=CHANGE_ME"
            })
            .Build();

        var devConn = DependencyInjection.ResolveDefaultConnectionString(
            config,
            new StubHostEnvironment(Environments.Development));
        Assert.Contains("Password=password123", devConn);
        Assert.DoesNotContain("CHANGE_ME", devConn);

        Assert.Throws<InvalidOperationException>(() =>
            DependencyInjection.ResolveDefaultConnectionString(
                config,
                new StubHostEnvironment(Environments.Production)));
    }

    [Fact]
    public void DotEnvLoader_WhenRunFromApiSubfolder_LoadsParentBackendDotEnvAndOverridesRootFallback()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"sf-dotenv-{Guid.NewGuid():N}");
        var gitDir = Path.Combine(tempRoot, ".git");
        var backendDir = Path.Combine(tempRoot, "backend");
        var apiDir = Path.Combine(backendDir, "SmartFitness.Api");
        Directory.CreateDirectory(gitDir);
        Directory.CreateDirectory(apiDir);

        var envKey = $"SF_TEST_VNPAY_URL_{Guid.NewGuid():N}";
        var rootOnlyKey = $"SF_TEST_ROOT_ONLY_{Guid.NewGuid():N}";

        try
        {
            File.WriteAllText(
                Path.Combine(tempRoot, ".env"),
                $"{envKey}=https://root-fallback.example.local\n{rootOnlyKey}=root-value\n");
            File.WriteAllText(
                Path.Combine(backendDir, ".env"),
                $"{envKey}=\"https://sandbox.vnpaytest.vn/paymentv2/vpcpay.html\"\n");

            var loaded = DotEnvLoader.LoadFromHierarchy(workingDirectory: apiDir, baseDirectory: apiDir);
            Assert.Contains(Path.Combine(backendDir, ".env"), loaded);
            Assert.Contains(Path.Combine(tempRoot, ".env"), loaded);
            Assert.Equal("https://sandbox.vnpaytest.vn/paymentv2/vpcpay.html", Environment.GetEnvironmentVariable(envKey));
            Assert.Equal("root-value", Environment.GetEnvironmentVariable(rootOnlyKey));
        }
        finally
        {
            Environment.SetEnvironmentVariable(envKey, null);
            Environment.SetEnvironmentVariable(rootOnlyKey, null);
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ResolveVnPayOptions_DerivesMatchingQueryUrl_AndNormalizesLoopbackIp()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["VnPay:TmnCode"] = "TESTTMN1",
                ["VnPay:HashSecret"] = "TESTSECRET1234567890TESTSECRET12",
                ["VnPay:BaseUrl"] = "https://sandbox.vnpaytest.vn/paymentv2/vpcpay.html",
                ["VnPay:ReturnUrl"] = "http://localhost:5173/payment/vnpay-return"
            })
            .Build();

        var resolved = DependencyInjection.ResolveVnPayOptions(
            config,
            new StubHostEnvironment(Environments.Development));

        Assert.Equal("https://sandbox.vnpaytest.vn/paymentv2/vpcpay.html", resolved.BaseUrl);
        Assert.Equal("https://sandbox.vnpaytest.vn/merchant_webapi/api/transaction", resolved.QueryUrl);

        var invoice = new Invoice
        {
            Id = Guid.NewGuid(),
            MemberId = Guid.NewGuid(),
            PlanKind = SubscriptionKind.Hv,
            FinalAmountVnd = 500_000m,
            VnpTxnRef = "SF20261224TEST",
            PaymentMethod = PaymentMethod.VnPay,
            Status = InvoiceStatus.Pending,
        };
        var url = VnPayHelper.BuildPaymentUrl(resolved.ToConfig(), invoice, "0.0.0.1", DateTimeOffset.UtcNow);
        Assert.StartsWith("https://sandbox.vnpaytest.vn/paymentv2/vpcpay.html?", url);
        Assert.Contains("vnp_IpAddr=127.0.0.1", url);
        Assert.DoesNotContain("vnp_IpAddr=0.0.0.1", url);
    }
}
