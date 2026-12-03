using SharpMail.Templates.Interfaces;
using SharpMail.Templates.Models;

namespace SharpMail.Templates.Files.Services;

public sealed class FileEmailTemplateSource(string rootDirectory) : IEmailTemplateSource
{
    private readonly string root = Path.GetFullPath(rootDirectory);

    public async Task<EmailTemplate?> GetAsync(string templateKey, CancellationToken cancellationToken = default)
    {
        TemplateKey.Validate(templateKey);
        cancellationToken.ThrowIfCancellationRequested();
        var directory = Path.Combine(root, templateKey);
        var subject = await ReadAsync("subject.liquid");
        if (subject is null) return null;
        return new(subject, await ReadAsync("body.html.liquid"), await ReadAsync("body.txt.liquid"));

        async Task<string?> ReadAsync(string name)
        {
            try { return await File.ReadAllTextAsync(Path.Combine(directory, name), cancellationToken); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }
    }
}
