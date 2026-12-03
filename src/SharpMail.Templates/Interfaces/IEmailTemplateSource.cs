using SharpMail.Templates.Models;

namespace SharpMail.Templates.Interfaces;

public interface IEmailTemplateSource
{
    Task<EmailTemplate?> GetAsync(string templateKey, CancellationToken cancellationToken = default);
}
