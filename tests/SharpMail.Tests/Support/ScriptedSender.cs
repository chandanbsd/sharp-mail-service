using SharpMail.Core.Models;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Data.Models;

namespace SharpMail.Tests.Support;

internal sealed class ScriptedSender : IEmailSender
{
    public Func<EmailMessageInput, Task<EmailSendResult>> Behavior { get; set; } = _ => Task.FromResult(new EmailSendResult(true, "provider-1"));

    public List<EmailMessageInput> Sent { get; } = [];

    public string Transport => "test";

    public Task<EmailSendResult> SubmitAsync(Guid attemptId, EmailMessageInput message, CancellationToken cancellationToken)
    {
        Sent.Add(message);
        return Behavior(message);
    }
}
