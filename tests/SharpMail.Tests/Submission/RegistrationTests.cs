using Microsoft.Extensions.DependencyInjection;
using SharpMail.Core.Extensions;
using SharpMail.Core.Options;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Data.Interfaces;
using SharpMail.Tests.Support;
using Xunit;

namespace SharpMail.Tests.Submission;

public sealed class RegistrationTests
{
    [Fact]
    public async Task A_bare_service_collection_with_no_logging_can_submit()
    {
        var services = new ServiceCollection().AddSharpMail<ScriptedSender>(options => options.RecipientWhitelist.Mode = WhitelistMode.Off);
        services.AddSingleton<IEmailAuditDataContext>(new InMemoryAuditStore());
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var submission = scope.ServiceProvider.GetRequiredService<IEmailSubmissionService>();
        var result = await submission.SubmitAsync(submission.NewAttemptId(), null, Samples.Message(), TestContext.Current.CancellationToken);
        Assert.True(result.OutcomePersisted);
    }

    [Fact]
    public void A_time_provider_the_host_registered_first_is_kept()
    {
        var host = new FakeTimeProvider();
        var services = new ServiceCollection().AddSingleton<TimeProvider>(host).AddSharpMail<ScriptedSender>();
        using var provider = services.BuildServiceProvider();
        Assert.Same(host, provider.GetRequiredService<TimeProvider>());
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
    }
}
