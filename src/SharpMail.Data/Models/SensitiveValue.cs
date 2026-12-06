using System.Text.Json;
using System.Text.Json.Serialization;

namespace SharpMail.Data.Models;

/// <summary>
/// A secret, such as a reset link, one-time code or access token, that the recipient must receive but the audit must not keep.
/// Create one with <see cref="Sensitive.Value"/>. A renderer reveals it while building the content to send and shows
/// <see cref="Placeholder"/> while building the copy to store. Anywhere else, printing or serializing it gives the placeholder.
/// </summary>
[JsonConverter(typeof(SensitiveValueJsonConverter))]
public sealed class SensitiveValue
{
    /// <summary>What stands in for the secret in the stored copy.</summary>
    public const string Placeholder = "[REDACTED]";

    private readonly string value;

    internal SensitiveValue(string value) => this.value = value;

    /// <summary>The secret while a renderer is revealing it, otherwise <see cref="Placeholder"/>.</summary>
    public override string ToString() => SensitiveRendering.IsRevealing ? value : Placeholder;

    internal sealed class SensitiveValueJsonConverter : JsonConverter<SensitiveValue>
    {
        public override SensitiveValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException("A sensitive value cannot be read back from JSON.");

        public override void Write(Utf8JsonWriter writer, SensitiveValue value, JsonSerializerOptions options) =>
            writer.WriteStringValue(Placeholder);
    }
}
