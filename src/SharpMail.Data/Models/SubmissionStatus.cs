namespace SharpMail.Data.Models;

/// <summary>Where an attempt stands. Only <see cref="Accepted"/> and <see cref="Failed"/> are final.</summary>
public enum SubmissionStatus
{
    /// <summary>Recorded, and the sender has not reported back.</summary>
    Pending,

    /// <summary>The sender reported acceptance, or a host resolved the attempt as accepted.</summary>
    Accepted,

    /// <summary>The sender explicitly rejected the message, or a host resolved the attempt as failed.</summary>
    Failed,

    /// <summary>The sender threw, timed out or was cancelled, so the message may or may not have been sent.</summary>
    Unknown
}
