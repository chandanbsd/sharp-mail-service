using System.Text.Json;
using SharpMail.Data;
using SharpMail.Data.Models;
using Xunit;

namespace SharpMail.Tests.Redaction;

public sealed class SensitiveValueTests
{
    [Fact]
    public void A_secret_prints_and_serializes_as_the_placeholder()
    {
        var secret = Sensitive.Value("hunter2");
        Assert.Equal("[REDACTED]", secret.ToString());
        Assert.Equal("\"[REDACTED]\"", AuditJson.Write(secret));
        Assert.Equal("{\"token\":\"[REDACTED]\"}", AuditJson.Write(new { token = secret }));
        Assert.Equal("x [REDACTED]", $"x {secret}");
    }

    [Fact]
    public void A_secret_is_shown_only_while_a_renderer_reveals_it()
    {
        var secret = Sensitive.Value("hunter2");
        using (SensitiveRendering.Reveal())
        {
            Assert.Equal("hunter2", secret.ToString());
            using (SensitiveRendering.Reveal()) Assert.Equal("hunter2", secret.ToString());
            Assert.Equal("hunter2", secret.ToString());
        }

        Assert.Equal("[REDACTED]", secret.ToString());
    }

    [Fact]
    public void A_secret_cannot_be_read_back_from_json() =>
        Assert.Throws<NotSupportedException>(() => JsonSerializer.Deserialize<SensitiveValue>("\"x\"", AuditJson.Options));

    [Fact]
    public void An_empty_secret_is_refused() => Assert.Throws<ArgumentException>(() => Sensitive.Value(string.Empty));
}
