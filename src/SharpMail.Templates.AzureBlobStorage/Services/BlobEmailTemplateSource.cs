using System.Text.Json;
using Azure;
using Azure.Storage.Blobs;
using SharpMail.Templates.Interfaces;
using SharpMail.Templates.Models;

namespace SharpMail.Templates.AzureBlobStorage.Services;

/// <summary>
/// Reads {templateKey}.json blobs containing subject, htmlBody and textBody fields.
/// The host owns the supplied container/client and template authoring.
/// </summary>
public sealed class BlobEmailTemplateSource(BlobContainerClient container) : IEmailTemplateSource
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<EmailTemplate?> GetAsync(string templateKey, CancellationToken cancellationToken = default)
    {
        TemplateKey.Validate(templateKey);
        try
        {
            var response = await container.GetBlobClient(templateKey + ".json").DownloadContentAsync(cancellationToken);
            return response.Value.Content.ToObjectFromJson<EmailTemplate>(JsonOptions)
                ?? throw new InvalidDataException("Template blob contains null.");
        }
        catch (RequestFailedException error) when (error.Status == 404 && error.ErrorCode == "BlobNotFound")
        {
            return null;
        }
    }
}
