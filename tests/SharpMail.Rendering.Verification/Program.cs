using System.Net;
using System.Text.Json;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.Azure.Cosmos;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using SharpMail.Core.Extensions;
using SharpMail.Core.Models;
using SharpMail.Core.Services.Interfaces;
using SharpMail.Data.Entities;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;
using SharpMail.Renderer.Liquid.Extensions;
using SharpMail.Renderer.Liquid.Services;
using SharpMail.Renderer.Razor.Extensions;
using SharpMail.Renderer.Razor.Services;
using SharpMail.Rendering.Verification;
using SharpMail.Templates;
using SharpMail.Templates.AzureBlobStorage.Services;
using SharpMail.Templates.AzureCosmosDb.Services;
using SharpMail.Templates.Files.Extensions;
using SharpMail.Templates.Files.Services;
using SharpMail.Templates.Models;
using SharpMail.Templates.Sql.Services;

var directory = Path.Combine(Path.GetTempPath(), "sharpmail-" + Guid.NewGuid());
Directory.CreateDirectory(Path.Combine(directory, "receipt"));
try
{
    var template = new EmailTemplate("Receipt for {{ name }}", "<p>Hello {{ name }}</p>", "Hello {{ name }}");
    var model = new Dictionary<string, object?> { ["name"] = "Alice & <Bob>" };
    await File.WriteAllTextAsync(Path.Combine(directory, "receipt/subject.liquid"), template.Subject);
    await File.WriteAllTextAsync(Path.Combine(directory, "receipt/body.html.liquid"), template.HtmlBody);
    await File.WriteAllTextAsync(Path.Combine(directory, "receipt/body.txt.liquid"), template.TextBody);
    var files = new FileEmailTemplateSource(directory);
    var liquid = new LiquidEmailRenderer(files);
    var rendered = await liquid.RenderAsync("receipt", model);
    Check(await new LiquidEmailRenderer().RenderAsync(template, model) == rendered, "Content rendering without a source");
    Check(rendered.Subject == "Receipt for Alice & <Bob>", "Liquid subject");
    Check(rendered.HtmlBody == "<p>Hello Alice &amp; &lt;Bob&gt;</p>", "Liquid HTML encoding");
    Check(rendered.TextBody == "Hello Alice & <Bob>", "Liquid text");
    Check(await files.GetAsync("missing") is null, "Missing file template");
    await Throws<ArgumentException>(() => files.GetAsync("../receipt"));
    await Throws<ArgumentException>(() => liquid.RenderAsync(template with { Subject = "{{ missing }}" }, model));
    await Throws<ArgumentException>(() => liquid.RenderAsync(template with { Subject = "{{ name | unknown }}" }, model));
    await Throws<ArgumentException>(() => liquid.RenderAsync(template with { Subject = "{% invalid %}" }, model));
    await Throws<ArgumentException>(() => liquid.RenderAsync(template with { Subject = "line1\nline2" }, model));
    await Throws<ArgumentException>(() => liquid.RenderAsync(template with { HtmlBody = null, TextBody = null }, model));
    Check((await liquid.RenderAsync(template with { HtmlBody = null }, model)).HtmlBody is null, "Text only");
    await Throws<ArgumentException>(() => liquid.RenderAsync(template with { TextBody = "{% for i in (1..200000) %}{{ i }}{% endfor %}" }, model));
    await Task.WhenAll(Enumerable.Range(0, 20).Select(async i =>
    {
        var concurrent = await liquid.RenderAsync(template, new Dictionary<string, object?> { ["name"] = i.ToString() });
        Check(concurrent.Subject == $"Receipt for {i}", "Isolated render models");
    }));
    await Throws<OperationCanceledException>(() => liquid.RenderAsync("receipt", model, new CancellationToken(true)));

    var sqlPath = Path.Combine(directory, "templates.db");
    var sqlConnectionString = $"Data Source={sqlPath}";
    await using (var connection = new SqliteConnection(sqlConnectionString))
    {
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE SharpMailTemplates (TemplateKey TEXT PRIMARY KEY, Subject TEXT NOT NULL, HtmlBody TEXT NULL, TextBody TEXT NULL); INSERT INTO SharpMailTemplates VALUES ('receipt', @subject, @html, @text)";
        command.Parameters.AddWithValue("@subject", template.Subject);
        command.Parameters.AddWithValue("@html", template.HtmlBody);
        command.Parameters.AddWithValue("@text", template.TextBody);
        await command.ExecuteNonQueryAsync();
    }
    var sql = new SqlEmailTemplateSource(() => new SqliteConnection(sqlConnectionString));
    Check(await new LiquidEmailRenderer(sql).RenderAsync("receipt", model) == rendered, "SQL template rendering");
    Check(await sql.GetAsync("missing") is null, "Missing SQL template");

    var json = JsonSerializer.SerializeToUtf8Bytes(template, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    var blob = new Mock<BlobClient>();
    blob.Setup(x => x.DownloadContentAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        Response.FromValue(BlobsModelFactory.BlobDownloadResult(new BinaryData(json)), Mock.Of<Response>()));
    var blobs = new Mock<BlobContainerClient>();
    blobs.Setup(x => x.GetBlobClient("orders/receipt.json")).Returns(blob.Object);
    var blobSource = new BlobEmailTemplateSource(blobs.Object);
    Check(await new LiquidEmailRenderer(blobSource).RenderAsync("orders/receipt", model) == rendered, "Blob template rendering");
    blob.Setup(x => x.DownloadContentAsync(It.IsAny<CancellationToken>()))
        .ThrowsAsync(new RequestFailedException(404, "missing", "BlobNotFound", null));
    Check(await blobSource.GetAsync("orders/receipt") is null, "Missing blob template");
    blob.Setup(x => x.DownloadContentAsync(It.IsAny<CancellationToken>()))
        .ThrowsAsync(new RequestFailedException(403, "forbidden"));
    await Throws<RequestFailedException>(() => blobSource.GetAsync("orders/receipt"));

    var cosmos = new Mock<Container>();
    cosmos.Setup(x => x.ReadItemStreamAsync("orders%2Freceipt", new PartitionKey("orders/receipt"),
        It.IsAny<ItemRequestOptions>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(() => new ResponseMessage(HttpStatusCode.OK) { Content = new MemoryStream(json) });
    var cosmosSource = new CosmosEmailTemplateSource(cosmos.Object);
    Check(await new LiquidEmailRenderer(cosmosSource).RenderAsync("orders/receipt", model) == rendered, "Cosmos template rendering");
    cosmos.Setup(x => x.ReadItemStreamAsync("orders%2Freceipt", new PartitionKey("orders/receipt"),
        It.IsAny<ItemRequestOptions>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(() => new ResponseMessage(HttpStatusCode.NotFound));
    Check(await cosmosSource.GetAsync("orders/receipt") is null, "Missing Cosmos template");

    cosmos.Setup(x => x.ReadItemStreamAsync("orders%2Freceipt", new PartitionKey("orders/receipt"),
        It.IsAny<ItemRequestOptions>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(() => new ResponseMessage(HttpStatusCode.Forbidden));
    await Throws<CosmosException>(() => cosmosSource.GetAsync("orders/receipt"));

    var builder = WebApplication.CreateBuilder();
    builder.Services.AddFileEmailTemplateSource(directory).AddLiquidEmailTemplates();
    builder.Services.AddRazorEmailTemplates(typeof(SharpMail.Rendering.Templates.TemplateAssembly).Assembly);
    await using var app = builder.Build();
    await using var scope = app.Services.CreateAsyncScope();
    var razor = scope.ServiceProvider.GetRequiredService<RazorEmailRenderer>();
    var razorRendered = await razor.RenderAsync("receipt", model);
    Check(razorRendered.Subject == rendered.Subject, "Compiled Razor subject");
    Check(razorRendered.HtmlBody?.TrimEnd() == rendered.HtmlBody, "Compiled Razor HTML");
    Check(razorRendered.TextBody?.TrimEnd() == rendered.TextBody, "Compiled Razor text");
    Check(await scope.ServiceProvider.GetRequiredService<LiquidEmailRenderer>().RenderAsync("receipt", model) == rendered,
        "Both renderers coexist");
    await Throws<ArgumentException>(() => razor.RenderAsync("missing", model));
    await Throws<ArgumentException>(() => razor.RenderAsync("../receipt", model));
    await Throws<OperationCanceledException>(() => razor.RenderAsync("receipt", model, new CancellationToken(true)));

    // Submission requires neither renderer nor source registration.
    var audit = new Mock<IEmailAuditDataContext>();
    audit.Setup(x => x.TryCreateAsync(It.IsAny<EmailAttempt>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
    audit.Setup(x => x.CompleteAsync(It.IsAny<EmailAttempt>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
    var sender = new Mock<IEmailSender>();
    sender.SetupGet(x => x.Transport).Returns("verification");
    sender.Setup(x => x.SubmitAsync(It.IsAny<Guid>(), It.IsAny<EmailMessageInput>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(new EmailSendResult(true));
    var services = new ServiceCollection().AddSharpMail<UnusedSender>(options => options.RecipientWhitelist.Mode = SharpMail.Core.Options.WhitelistMode.Off);
    services.AddSingleton(audit.Object).AddSingleton(sender.Object);
    await using var provider = services.BuildServiceProvider();
    await using var submissionScope = provider.CreateAsyncScope();
    var submission = submissionScope.ServiceProvider.GetRequiredService<IEmailSubmissionService>();
    foreach (var content in new[] { rendered, razorRendered, new TemplateRenderResult("External", null, "Already rendered") })
    {
        var message = new EmailMessageInput(new("sender@example.com"), [new("reader@example.com")], [], [], null, content);
        var result = await submission.SubmitAsync(submission.NewAttemptId(), null, message, CancellationToken.None);
        Check(result.OutcomePersisted, "Final content submitted");
        sender.Verify(x => x.SubmitAsync(It.IsAny<Guid>(), It.Is<EmailMessageInput>(m => m.Content == content && m.To.Length == 1), It.IsAny<CancellationToken>()), Times.Once);
    }
    Console.WriteLine("Rendering verification passed: files, SQL, Blob/Cosmos SDK contracts, Liquid, compiled Razor, final-content submission.");
}
finally
{
    SqliteConnection.ClearAllPools();
    Directory.Delete(directory, recursive: true);
}

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static async Task Throws<T>(Func<Task> action) where T : Exception
{
    try { await action(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}");
}
