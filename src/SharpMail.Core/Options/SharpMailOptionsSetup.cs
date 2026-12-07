using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace SharpMail.Core.Options;

internal sealed class SharpMailOptionsSetup(
    IConfiguration? configuration = null) : IConfigureOptions<SharpMailOptions>
{
    public void Configure(SharpMailOptions options) => configuration?.GetSection(SharpMailOptions.SectionName).Bind(options);
}
