namespace SharpMail.Core.Exceptions;

/// <summary>The whitelist header could not be rendered, so the message was not sent.</summary>
public sealed class RecipientWhitelistException(
    string message,
    Exception? inner = null) : InvalidOperationException(message, inner);
