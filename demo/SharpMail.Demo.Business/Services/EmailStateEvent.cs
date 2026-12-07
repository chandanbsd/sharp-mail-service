namespace SharpMail.Demo.Business.Services;

public sealed record EmailStateEvent(Guid AttemptId, string State, string? RecipientAddress = null, string? ProviderEventId = null);
