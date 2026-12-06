namespace SharpMail.Data.Models;

/// <summary>A custom message header such as List-Unsubscribe.</summary>
public sealed record HeaderInput(
    string Name,
    string Value);
