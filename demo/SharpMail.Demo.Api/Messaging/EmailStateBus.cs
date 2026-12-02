using Azure.Messaging.ServiceBus;
using SharpMail.Demo.Business.Services;

namespace SharpMail.Demo.Api.Messaging;

internal sealed class EmailStateBus(ServiceBusSender sender, ILogger<EmailStateBus> logger) : IEmailStatePublisher
{
    public async Task PublishAsync(EmailStateEvent state, CancellationToken token)
    {
        var message = new ServiceBusMessage(BinaryData.FromObjectAsJson(state))
        {
            ContentType = "application/json",
            Subject = state.State,
            CorrelationId = state.AttemptId.ToString()
        };
        try
        {
            await sender.SendMessageAsync(message, token);
        }
        catch (Exception error) when (!token.IsCancellationRequested)
        {
            // The audit already committed. Report a notification outage independently of the send.
            logger.LogError(error, "Could not publish {State} for attempt {AttemptId}", state.State, state.AttemptId);
        }
    }
}
