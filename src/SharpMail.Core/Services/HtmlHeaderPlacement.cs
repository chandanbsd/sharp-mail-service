using System.Text.RegularExpressions;

namespace SharpMail.Core.Services;

/// <summary>Places a header at the top of the visible body of an HTML document.</summary>
internal static partial class HtmlHeaderPlacement
{
    public static string Insert(string html, string header)
    {
        // Search a copy in which comments, scripts and styles are blanked, so markup inside them is never mistaken for structure.
        var masked = Hidden().Replace(html, match => new string(' ', match.Length));
        foreach (var pattern in new[] { BodyTag(), HeadEnd(), HtmlTag(), Doctype() })
        {
            var match = pattern.Match(masked);
            if (match.Success) return html.Insert(match.Index + match.Length, header);
        }

        return header + html;
    }

    [GeneratedRegex(@"<!--.*?(-->|\z)|<(script|style)\b.*?(</\2\s*>|\z)", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Hidden();

    [GeneratedRegex("""<body(?=[\s>/])(?:[^>"']|"[^"]*"|'[^']*')*>""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BodyTag();

    [GeneratedRegex(@"</head\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HeadEnd();

    [GeneratedRegex("""<html(?=[\s>/])(?:[^>"']|"[^"]*"|'[^']*')*>""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HtmlTag();

    [GeneratedRegex(@"<!doctype[^>]*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Doctype();
}
