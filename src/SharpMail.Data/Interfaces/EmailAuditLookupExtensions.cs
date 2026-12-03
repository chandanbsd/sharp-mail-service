namespace SharpMail.Data.Interfaces;

public static class EmailAuditLookupExtensions
{
    public static async Task<Guid?> ResolveProviderAttemptAsync(this IEmailAuditDataContext context,
        string? transport, string? providerMessageId, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(transport);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerMessageId);
        var matches = await context.FindByProviderIdAsync(transport, providerMessageId, token);
        return matches.Count == 1 ? matches[0] : null;
    }
}
