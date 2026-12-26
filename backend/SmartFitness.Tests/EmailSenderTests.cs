using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Net.Sockets;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using SmartFitness.Core.Common;
using SmartFitness.Infra;
using SmartFitness.Infra.Services;
using Xunit;

namespace SmartFitness.Tests;

public class EmailSenderTests
{
    private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "SmartFitness.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    [Fact]
    public void ResolveEmailOptions_ReadsSmtpConfigAndDefaultsFromSmtpUser()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Email:Provider"] = "smtp",
                ["Email:SmtpHost"] = "smtp.gmail.com",
                ["Email:SmtpPort"] = "587",
                ["Email:SmtpUser"] = "gym.sender@gmail.com",
                ["Email:SmtpPass"] = "app-password-secret"
            })
            .Build();

        var options = DependencyInjection.ResolveEmailOptions(config, new FakeHostEnvironment("Development"));

        Assert.Equal("smtp", options.Provider);
        Assert.Equal("smtp.gmail.com", options.SmtpHost);
        Assert.Equal(587, options.SmtpPort);
        Assert.Equal("gym.sender@gmail.com", options.ResolveFromAddress());
        Assert.Equal(EmailOptions.DefaultFromName, options.FromName);
        Assert.True(options.EnableSsl);
        Assert.True(options.UseSmtp());
    }

    [Fact]
    public void ResolveEmailOptions_ForcesConsoleInTestingEnvironment()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Email:Provider"] = "smtp",
                ["Email:SmtpHost"] = "smtp.gmail.com",
                ["Email:SmtpPort"] = "587",
                ["Email:SmtpUser"] = "gym.sender@gmail.com",
                ["Email:SmtpPass"] = "app-password-secret"
            })
            .Build();

        var options = DependencyInjection.ResolveEmailOptions(config, new FakeHostEnvironment("Testing"));

        Assert.Equal(EmailOptions.ProviderConsole, options.Provider);
        Assert.False(options.UseSmtp());
    }

    [Fact]
    public async Task SmtpEmailSender_SkipsPhoneOrInvalidRecipientWithoutThrowing()
    {
        var options = new EmailOptions
        {
            Provider = "smtp",
            SmtpHost = "smtp.gmail.com",
            SmtpPort = 587,
            SmtpUser = "gym.sender@gmail.com",
            SmtpPass = "app-password-secret"
        };
        var sender = new SmtpEmailSender(options, NullLogger<SmtpEmailSender>.Instance);

        await sender.SendAsync("0901234567", "OTP", "Mã OTP: 123456");
        await sender.SendAsync("   ", "OTP", "Mã OTP: 123456");
    }

    [Fact]
    public async Task SmtpEmailSender_ThrowsDomainExceptionWhenUnconfigured()
    {
        var options = new EmailOptions
        {
            Provider = "smtp",
            SmtpHost = "smtp.gmail.com",
            SmtpPort = 587,
            SmtpUser = "gym.sender@gmail.com",
            SmtpPass = "CHANGE_ME"
        };
        var sender = new SmtpEmailSender(options, NullLogger<SmtpEmailSender>.Instance);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            sender.SendAsync("member@example.com", "Smart Fitness OTP", "Mã OTP: 654321"));

        Assert.Equal("EMAIL_NOT_CONFIGURED", ex.Code);
        Assert.Equal(500, ex.StatusCode);
    }

    [Fact]
    public void BuildHtmlBody_EncodesHtmlAndHighlightsSixDigitOtp()
    {
        var html = SmtpEmailSender.BuildHtmlBody(
            "Smart Fitness - Mã OTP <script>",
            "Xin chào <An>,\n\nMã OTP đặt lại mật khẩu của bạn là: 482910\nHiệu lực 10 phút.");

        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("<An>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("&lt;An&gt;", html);
        Assert.Contains("482910", html);
        Assert.Contains("Mã xác thực OTP", html);
    }

    [Fact]
    public void BuildMailMessage_IncludesMessageIdAndSinglePlainHtmlViews()
    {
        using var message = SmtpEmailSender.BuildMailMessage(
            "dieutam2005hg@gmail.com",
            "Smart Fitness",
            new MailAddress("duytan2005hg@gmail.com"),
            "Smart Fitness - Mã OTP đặt lại mật khẩu",
            "Mã OTP của bạn là: 123456");

        Assert.Equal(string.Empty, message.Body);
        Assert.False(string.IsNullOrWhiteSpace(message.Headers["Message-ID"]));
        Assert.Single(message.ReplyToList);
        Assert.Equal(2, message.AlternateViews.Count);
        Assert.Equal(MediaTypeNames.Text.Plain, message.AlternateViews[0].ContentType.MediaType);
        Assert.Equal(MediaTypeNames.Text.Html, message.AlternateViews[1].ContentType.MediaType);
    }

    [Fact]
    public async Task SmtpEmailSender_UnreachablePort_ThrowsEmailSendFailed502()
    {
        int unusedPort;
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            unusedPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        var options = new EmailOptions
        {
            Provider = "smtp",
            SmtpHost = "127.0.0.1",
            SmtpPort = unusedPort,
            SmtpUser = "gym.sender@gmail.com",
            SmtpPass = "app-password-secret",
            EnableSsl = false,
            TimeoutSeconds = 3
        };
        var sender = new SmtpEmailSender(options, NullLogger<SmtpEmailSender>.Instance);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            sender.SendAsync("member@example.com", "Smart Fitness OTP", "Mã OTP: 123456"));

        Assert.Equal("EMAIL_SEND_FAILED", ex.Code);
        Assert.Equal(502, ex.StatusCode);
    }
}
