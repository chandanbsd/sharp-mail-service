namespace SharpMail.Core.Exceptions;

public sealed class RecipientWhitelistException : InvalidOperationException
{
    public RecipientWhitelistException()
        : base("SharpMail:RecipientWhitelist must contain at least one valid email address when enabled.") { }

    internal RecipientWhitelistException(string message, Exception? inner = null)
        : base(message, inner) { }
}
