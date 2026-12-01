using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SharpMail.Demo.Data.EmailAudit;

internal sealed class AuditSinkInitializer(
    string sinkName,
    Func<CancellationToken, Task> provisionSink,
    ILogger<AuditSinkInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // A container can be running before it accepts requests. Complete provisioning before the API listens.
        using var startupDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        startupDeadline.CancelAfter(TimeSpan.FromMinutes(3));

        while (true)
        {
            try
            {
                await provisionSink(startupDeadline.Token);
                logger.LogInformation("Audit sink {AuditSink} is ready", sinkName);
                return;
            }
            catch (Exception exception) when (!startupDeadline.IsCancellationRequested)
            {
                logger.LogWarning("Waiting for audit sink {AuditSink} after {ExceptionType}", sinkName, exception.GetType().Name);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(3), startupDeadline.Token);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new TimeoutException($"Audit sink '{sinkName}' did not become ready within three minutes.", exception);
                }
            }
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
