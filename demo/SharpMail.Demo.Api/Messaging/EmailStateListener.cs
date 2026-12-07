using Azure.Messaging.ServiceBus;
using SharpMail.Demo.Business.Services;

namespace SharpMail.Demo.Api.Messaging;

internal sealed class EmailStateListener(ServiceBusProcessor processor, ILogger<EmailStateListener> logger)
    : IHostedService
{
    public Task StartAsync(CancellationToken token)
    {
        processor.ProcessMessageAsync += ReceiveAsync;
        processor.ProcessErrorAsync += error =>
        {
            logger.LogError(error.Exception, "Service Bus listener error on {Entity}", error.EntityPath);
            return Task.CompletedTask;
        };
        return processor.StartProcessingAsync(token);
    }

    public Task StopAsync(CancellationToken token) => processor.StopProcessingAsync(token);

    private Task ReceiveAsync(ProcessMessageEventArgs args)
    {
        var state = args.Message.Body.ToObjectFromJson<EmailStateEvent>();
        if (state?.RecipientAddress is { } address)
            logger.LogInformation("Email {AttemptId} {State} for {Address}", state.AttemptId, state.State, address);
        else if (state is not null)
            logger.LogInformation("Email {AttemptId} {State}", state.AttemptId, state.State);
        return Task.CompletedTask;
    }
}
