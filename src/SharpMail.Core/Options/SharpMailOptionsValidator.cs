using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace SharpMail.Core.Options;

internal sealed class SharpMailOptionsValidator(
    IConfiguration? configuration = null) : IValidateOptions<SharpMailOptions>
{
    public ValidateOptionsResult Validate(string? name, SharpMailOptions options)
    {
        var failures = new List<string>();
        var whitelist = options.RecipientWhitelist;
        if (whitelist.Mode is null || !Enum.IsDefined(whitelist.Mode.Value))
            failures.Add("Set SharpMail:RecipientWhitelist:Mode to Off or Redirect.");
        else if (whitelist.Mode == WhitelistMode.Redirect)
        {
            if (whitelist.Addresses.Length == 0)
                failures.Add("SharpMail:RecipientWhitelist:Addresses must list at least one address when Mode is Redirect. " +
                    "Use a JSON array, or one indexed key per address such as SharpMail__RecipientWhitelist__Addresses__0 in environment variables.");
            foreach (var address in whitelist.Addresses.Where(a => !MailAddress.TryCreate(a, out var parsed) || parsed.Address != a))
                failures.Add($"SharpMail:RecipientWhitelist:Addresses entry '{address}' is not a valid email address.");
        }

        if (options.MaxRecipients < 1) failures.Add("SharpMail:MaxRecipients must be at least 1.");
        if (options.MaxMessageBytes < 1) failures.Add("SharpMail:MaxMessageBytes must be at least 1.");
        if (options.FingerprintKey is { Length: < 16 }) failures.Add("SharpMail:FingerprintKey must be at least 16 characters.");
        if (options.PreviousFingerprintKeys.Any(key => string.IsNullOrEmpty(key) || key.Length < 16))
            failures.Add("Previous fingerprint keys must contain at least 16 characters.");
        if (configuration is not null)
        {
            CheckKeys(SharpMailOptions.SectionName, SharpMailOptions.KnownKeys, failures);
            CheckKeys($"{SharpMailOptions.SectionName}:{nameof(SharpMailOptions.RecipientWhitelist)}", RecipientWhitelistOptions.KnownKeys, failures);
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private void CheckKeys(string path, string[] known, List<string> failures)
    {
        foreach (var child in configuration!.GetSection(path).GetChildren())
        {
            if (!known.Contains(child.Key, StringComparer.OrdinalIgnoreCase))
                failures.Add($"Unknown setting {child.Path}. Known settings: {string.Join(", ", known)}.");
        }
    }
}
