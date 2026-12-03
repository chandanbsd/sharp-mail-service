using SharpMail.Core.Models;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Data.Models;

namespace SharpMail.Rendering.Verification;

public sealed class UnusedSender : IEmailSender
{
    public string Transport => "unused";
    public Task<EmailSendResult> SubmitAsync(Guid attemptId, EmailMessageInput message, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The test supplies its own sender.");
}
