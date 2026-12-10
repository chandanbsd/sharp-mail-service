namespace SharpMail.Data.Models;

/// <summary>Lets a renderer reveal sensitive values for the duration of one render of the content to send.</summary>
public static class SensitiveRendering
{
    private static readonly AsyncLocal<bool> Revealing = new();

    internal static bool IsRevealing => Revealing.Value;

    /// <summary>Starts revealing sensitive values on this logical flow. Dispose the result to stop.</summary>
    public static IDisposable Reveal() => SetVisibility(true);

    /// <summary>Hides values even when rendering inside an outer reveal scope.</summary>
    public static IDisposable Hide() => SetVisibility(false);

    private static IDisposable SetVisibility(bool reveal)
    {
        var previous = Revealing.Value;
        Revealing.Value = reveal;
        return new Scope(previous);
    }

    private sealed class Scope(
        bool previous) : IDisposable
    {
        public void Dispose() => Revealing.Value = previous;
    }
}
