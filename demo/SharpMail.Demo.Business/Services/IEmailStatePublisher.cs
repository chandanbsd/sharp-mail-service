namespace SharpMail.Demo.Business.Services;

public interface IEmailStatePublisher
{
    Task PublishAsync(EmailStateEvent state, CancellationToken token);
}
