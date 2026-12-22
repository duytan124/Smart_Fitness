using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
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
}
