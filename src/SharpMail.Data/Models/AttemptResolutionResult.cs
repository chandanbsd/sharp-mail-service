namespace SharpMail.Data.Models;

/// <summary>What happened when a host tried to resolve an unclear attempt.</summary>
public enum AttemptResolutionResult
{
    /// <summary>The attempt now has the requested final status.</summary>
    Resolved,

    /// <summary>No attempt has that ID.</summary>
    NotFound,

    /// <summary>The attempt was not Pending or Unknown, or changed while resolving.</summary>
    NotResolvable
}
