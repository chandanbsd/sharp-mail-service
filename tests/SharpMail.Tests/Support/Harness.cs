using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SharpMail.Core.Extensions;
using SharpMail.Core.Options;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Data.Interfaces;

namespace SharpMail.Tests.Support;

internal sealed class Harness : IAsyncDisposable
{
    private readonly ServiceProvider provider;
    private readonly AsyncServiceScope scope;

    public Harness(Action<SharpMailOptions>? configure = null, IConfiguration? configuration = null, IEmailAuditStore? store = null)
    {
        var services = new ServiceCollection();
        if (configuration is not null) services.AddSingleton(configuration);
        services.AddLogging(logging => logging.AddProvider(Logs));
        services.AddSharpMail<ScriptedSender>(configure ?? (options => options.RecipientWhitelist.Mode = WhitelistMode.Off));
        services.AddSingleton(Sender).AddSingleton<IEmailSender>(Sender).AddSingleton<IEmailAuditStore>(store ?? Store);
        provider = services.BuildServiceProvider();
        scope = provider.CreateAsyncScope();
    }

    public ScriptedSender Sender { get; } = new();

    public CapturingLoggerProvider Logs { get; } = new();

    public InMemoryAuditStore Store { get; } = new();

    public IEmailSubmissionService Submission => scope.ServiceProvider.GetRequiredService<IEmailSubmissionService>();

    public IEmailAuditService Audit => scope.ServiceProvider.GetRequiredService<IEmailAuditService>();

    public IServiceProvider Services => scope.ServiceProvider;

    public static IConfiguration Json(params string[] documents)
    {
        var builder = new ConfigurationBuilder();
        foreach (var document in documents) builder.AddJsonStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(document)));
        return builder.Build();
    }

    public async ValueTask DisposeAsync()
    {
        await scope.DisposeAsync();
        await provider.DisposeAsync();
    }
}
