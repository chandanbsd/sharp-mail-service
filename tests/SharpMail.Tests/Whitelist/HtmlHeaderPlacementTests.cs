using SharpMail.Core.Services;
using Xunit;

namespace SharpMail.Tests.Whitelist;

public sealed class HtmlHeaderPlacementTests
{
    [Theory]
    [InlineData("<html><body class=\"a\"><p>x</p></body></html>", "<html><body class=\"a\">[H]<p>x</p></body></html>")]
    [InlineData("<!DOCTYPE html><html><head><title>t</title></head><p>x</p></html>", "<!DOCTYPE html><html><head><title>t</title></head>[H]<p>x</p></html>")]
    [InlineData("<!DOCTYPE html><html><p>x</p></html>", "<!DOCTYPE html><html>[H]<p>x</p></html>")]
    [InlineData("<!DOCTYPE html><p>x</p>", "<!DOCTYPE html>[H]<p>x</p>")]
    [InlineData("<p>x</p>", "[H]<p>x</p>")]
    [InlineData("<html><!-- <body> --><body><p>x</p></body></html>", "<html><!-- <body> --><body>[H]<p>x</p></body></html>")]
    [InlineData("<html><head><script>var s = '<body>';</script></head><body>x</body></html>", "<html><head><script>var s = '<body>';</script></head><body>[H]x</body></html>")]
    [InlineData("<BODY style='a>b'>x</BODY>", "<BODY style='a>b'>[H]x</BODY>")]
    public void The_header_lands_in_the_visible_body(string html, string expected) =>
        Assert.Equal(expected, HtmlHeaderPlacement.Insert(html, "[H]"));
}
