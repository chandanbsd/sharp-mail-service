namespace SharpMail.Core.Models;

/// <summary>What a sender reports. Throwing instead means the outcome is unknown.</summary>
/// <param name="Accepted">True when the provider accepted the message. False means the provider explicitly rejected it.</param>
/// <param name="ProviderMessageId">The provider's message ID, up to 256 characters, when it has one.</param>
/// <param name="FailureCode">A short diagnostic code for a rejection. Do not include message content or secrets.</param>
public sealed record EmailSendResult(
    bool Accepted,
    string? ProviderMessageId = null,
    string? FailureCode = null);
