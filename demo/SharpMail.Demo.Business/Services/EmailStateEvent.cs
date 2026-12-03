namespace SharpMail.Demo.Business.Services;

public sealed record EmailStateEvent(Guid AttemptId, string State, string? RecipientRole = null,
    int? RecipientIndex = null, string? ProviderEventId = null);
