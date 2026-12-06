namespace SharpMail.Core.Options;

/// <summary>Whether outgoing mail is redirected to a fixed list of addresses.</summary>
public enum WhitelistMode
{
    /// <summary>Deliver to the intended recipients.</summary>
    Off,

    /// <summary>Deliver every message to the listed addresses only.</summary>
    Redirect
}
