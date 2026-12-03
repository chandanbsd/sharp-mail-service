using System.Net;
using System.Text.Json;
using Microsoft.Azure.Cosmos;
using SharpMail.Templates.Interfaces;
using SharpMail.Templates.Models;

namespace SharpMail.Templates.AzureCosmosDb.Services;

/// <summary>
/// Reads JSON items with subject, htmlBody and textBody fields. Use a container partitioned by /templateKey;
/// set templateKey to the logical key and id to Uri.EscapeDataString(templateKey) when writing items.
/// The host owns the supplied container/client and template authoring.
/// </summary>
public sealed class CosmosEmailTemplateSource(Container container) : IEmailTemplateSource
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<EmailTemplate?> GetAsync(string templateKey, CancellationToken cancellationToken = default)
    {
        TemplateKey.Validate(templateKey);
        // Cosmos IDs cannot contain slashes. The partition key keeps the original logical key.
        var id = Uri.EscapeDataString(templateKey);
        using var response = await container.ReadItemStreamAsync(id, new PartitionKey(templateKey),
            cancellationToken: cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        return await JsonSerializer.DeserializeAsync<EmailTemplate>(response.Content, JsonOptions, cancellationToken)
            ?? throw new InvalidDataException("Template item contains null.");
    }
}
