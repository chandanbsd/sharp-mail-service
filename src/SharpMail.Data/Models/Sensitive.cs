namespace SharpMail.Data.Models;

/// <summary>Marks template model values as sensitive. Use it only for secrets such as reset links and one-time codes.</summary>
public static class Sensitive
{
    /// <summary>Wraps a secret so the stored copy of the message shows <see cref="SensitiveValue.Placeholder"/> instead.</summary>
    public static SensitiveValue Value(string secret)
    {
        ArgumentException.ThrowIfNullOrEmpty(secret);
        return new SensitiveValue(secret);
    }
}
