using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartFitness.Core.Interfaces;

namespace SmartFitness.Infra.Services;

public sealed class ConsoleEmailSender(
    ILogger<ConsoleEmailSender> logger,
    IHostEnvironment environment) : IEmailSender
{
    public Task SendAsync(
        string to,
        string subject,
        string body,
        CancellationToken ct = default)
    {
        try
        {
            if (environment.IsDevelopment())
            {
                logger.LogInformation(
                    "[DEV EMAIL] To: {Recipient} | Subject: {Subject} | Body: {Body}",
                    to,
                    subject,
                    body);
            }
            else
            {
                logger.LogInformation(
                    "[EMAIL] Dispatched email to {Recipient} with subject {Subject}",
                    to,
                    subject);
            }
        }
        catch
        {
            // Console email sender must never throw and break calling flows.
        }

        return Task.CompletedTask;
    }
}
