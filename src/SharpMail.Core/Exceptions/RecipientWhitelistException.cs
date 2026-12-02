namespace SharpMail.Core.Exceptions;

public sealed class RecipientWhitelistException() : InvalidOperationException(
    "SharpMail:RecipientWhitelist must contain at least one valid email address when enabled.");
