using Microsoft.Extensions.DependencyInjection;
using SharpMail.Core.Extensions;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Data.Interfaces;

namespace SharpMail.Tests.Support;

internal sealed class Harness : IAsyncDisposable
{
    private readonly ServiceProvider provider;
    private readonly AsyncServiceScope scope;

    public Harness()
    {
        var services = new ServiceCollection().AddSharpMail<ScriptedSender>();
        services.AddSingleton(Sender).AddSingleton<IEmailSender>(Sender).AddSingleton<IEmailAuditDataContext>(Store);
        provider = services.BuildServiceProvider();
        scope = provider.CreateAsyncScope();
    }

    public ScriptedSender Sender { get; } = new();

    public InMemoryAuditStore Store { get; } = new();

    public IEmailSubmissionService Submission => scope.ServiceProvider.GetRequiredService<IEmailSubmissionService>();

    public IEmailAuditService Audit => scope.ServiceProvider.GetRequiredService<IEmailAuditService>();

    public async ValueTask DisposeAsync()
    {
        await scope.DisposeAsync();
        await provider.DisposeAsync();
    }
}
