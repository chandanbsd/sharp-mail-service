using System.Text.Encodings.Web;
using Fluid;
using SharpMail.Core.Exceptions;
using SharpMail.Data.Models;

namespace SharpMail.Core.Services;

internal static class WhitelistHeaderRenderer
{
    private static readonly FluidParser Parser = new();
    private static readonly TemplateOptions Options = new TemplateOptionsBuilder().WithStrictVariables(true)
        .WithStrictFilters(true).WithMaxSteps(100_000).Build();

    public static async Task<string> RenderAsync(string fileName, string? directory, EmailMessageInput message,
        TextEncoder? encoder, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = OpenTemplate(directory, fileName);
            using var reader = new StreamReader(stream);
            var source = await reader.ReadToEndAsync(cancellationToken);
            if (!Parser.TryParse(source, out var template, out var error))
                throw new RecipientWhitelistException($"Invalid whitelist header {fileName}: {error}");

            var context = new TemplateContext(Options);
            context.SetValue("original_to", message.To.Select(m => m.Address).ToArray());
            context.SetValue("original_cc", message.Cc.Select(m => m.Address).ToArray());
            context.SetValue("original_bcc", message.Bcc.Select(m => m.Address).ToArray());
            return encoder is null ? await template.RenderAsync(context) : await template.RenderAsync(context, encoder);
        }
        catch (Exception error) when (error is not RecipientWhitelistException &&
            error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            throw new RecipientWhitelistException($"Could not render whitelist header {fileName}.", error);
        }
    }

    private static Stream OpenTemplate(string? directory, string fileName)
    {
        if (!string.IsNullOrEmpty(directory))
        {
            try
            {
                return File.OpenRead(Path.Combine(directory, fileName));
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }

        return typeof(WhitelistHeaderRenderer).Assembly.GetManifestResourceStream($"SharpMail.Core.Templates.{fileName}")
            ?? throw new InvalidOperationException($"Missing embedded whitelist header {fileName}.");
    }
}
