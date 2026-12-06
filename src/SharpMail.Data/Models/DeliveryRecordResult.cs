namespace SharpMail.Data.Models;

/// <summary>What recording a delivery event did.</summary>
public enum DeliveryRecordResult
{
    /// <summary>The event was new and is now part of the attempt's history.</summary>
    Recorded,

    /// <summary>The same event for the same address was already recorded.</summary>
    Duplicate,

    /// <summary>No attempt matched the attempt ID, or the provider ID matched none or several.</summary>
    Unmatched
}
