#:property PublishAot=false
#:project ../src/SharpMail.Core/SharpMail.Core.csproj

using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using SharpMail.Core.Models;
using SharpMail.Data;
using SharpMail.Data.Models;

namespace SharpMail.Demo;

internal sealed class Walkthrough(
    HttpClient apiClient,
    HttpClient inboxClient)
{
    public static async Task<int> Main(string[] args)
    {
        var apiPortsBySink = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["sql"] = 18081,
            ["blobs"] = 18082,
            ["cosmos"] = 18083
        };
        var auditSinks = args.Length == 0 ? apiPortsBySink.Keys.ToArray() : args;
        if (auditSinks.Any(sink => !apiPortsBySink.ContainsKey(sink)))
        {
            Console.Error.WriteLine("Usage: dotnet run demo/Walkthrough.cs -- [sql] [blobs] [cosmos]");
            return 2;
        }

        using var inboxClient = new HttpClient { BaseAddress = new Uri("http://localhost:18025") };
        foreach (var auditSink in auditSinks)
        {
            using var apiClient = new HttpClient { BaseAddress = new Uri($"http://localhost:{apiPortsBySink[auditSink]}") };
            Console.WriteLine($"Verifying audit sink {auditSink} at {apiClient.BaseAddress}");
            await new Walkthrough(apiClient, inboxClient).RunAsync(auditSink);
        }

        return 0;
    }

    private async Task RunAsync(string auditSink)
    {
        using var configurationResponse = await apiClient.GetAsync("/");
        var configuration = await ReadAsync<JsonObject>(configurationResponse);
        Require(string.Equals(configuration["store"]?.GetValue<string>(), auditSink, StringComparison.OrdinalIgnoreCase),
            "The running API must use the requested audit sink.");

        // Preview the receipt, then submit those exact bodies with the application's envelope.
        using var previewResponse = await apiClient.PostAsJsonAsync("/preview", new
        {
            templateKey = "orders/receipt",
            model = new { orderNumber = "42", customerName = "Pat & Jo" }
        });
        var receiptContent = await ReadAsync<TemplateRenderResult>(previewResponse);
        Require(receiptContent.HtmlBody?.Contains("Pat &amp; Jo") == true &&
            receiptContent.TextBody?.Contains("Pat & Jo") == true, "Expected escaping only in the HTML preview.");

        var receiptMessage = new EmailMessageInput(
            Sender: new("store@demo.invalid", "Example Store"),
            To: [new("customer@demo.invalid", "Pat & Jo")],
            Cc: [new("accounts@demo.invalid")],
            Bcc: [new("archive@demo.invalid")],
            ReplyTo: new("support@demo.invalid", "Store Support"),
            Content: receiptContent).Normalize();

        await VerifyReceiptAsync(receiptMessage);
        await VerifyRedactionAsync(receiptMessage);
        await VerifySmtpRejectionAsync(receiptMessage);
        await VerifyConcurrentSubmissionsAsync(receiptMessage);
    }

    private async Task VerifyReceiptAsync(EmailMessageInput receiptMessage)
    {
        var attemptId = await AllocateAttemptIdAsync();
        using var unsubmittedAttempt = await apiClient.GetAsync(AttemptPath(attemptId));
        Require(unsubmittedAttempt.StatusCode == HttpStatusCode.NotFound, "Allocating an ID should leave storage untouched.");

        using var submissionResponse = await SubmitAsync(attemptId, receiptMessage);
        var submission = await ReadAsync<EmailSubmissionResult>(submissionResponse);
        Require(submission.Attempt.Status == SubmissionStatus.Accepted && submission.OutcomePersisted,
            "Expected persisted SMTP acceptance.");

        // A retry uses the same attempt ID and payload. Changing the payload under that ID conflicts.
        using var retryResponse = await SubmitAsync(attemptId, receiptMessage);
        Require((await ReadAsync<EmailSubmissionResult>(retryResponse)).Reused, "Expected the existing attempt.");
        var changedMessage = receiptMessage with { Content = receiptMessage.Content with { Subject = "Changed" } };
        using var conflictResponse = await SubmitAsync(attemptId, changedMessage);
        Require(conflictResponse.StatusCode == HttpStatusCode.Conflict, "Changed content must conflict.");

        // Simulate two webhook styles. Use the original recipient role and zero-based position in that list.
        var occurredAtUtc = DateTimeOffset.UtcNow;
        await VerifyDeliveryCallbackAsync(new
        {
            attemptId,
            notification = new DeliveryNotificationInput("receipt-delivered", "customer@demo.invalid", DeliveryKind.Delivered, occurredAtUtc)
        });
        await VerifyDeliveryCallbackAsync(new
        {
            submission.Attempt.Transport,
            submission.Attempt.ProviderMessageId,
            notification = new DeliveryNotificationInput("receipt-bounced", "accounts@demo.invalid", DeliveryKind.Bounced, occurredAtUtc)
        });

        var audit = await GetAuditAsync(attemptId);
        Require(AuditJson.Write(audit.Attempt.Message) == AuditJson.Write(receiptMessage),
            "The audit must retain the complete finalized envelope and both bodies.");
        Require(audit.Attempt.AcceptedBySdkAtUtc.HasValue, "Expected an SMTP acceptance timestamp.");
        Require(audit.DeliveryEvents.Count == 2 &&
            audit.DeliveryEvents.Any(delivery => delivery.Notification is { RecipientAddress: "customer@demo.invalid", Kind: DeliveryKind.Delivered }) &&
            audit.DeliveryEvents.Any(delivery => delivery.Notification is { RecipientAddress: "accounts@demo.invalid", Kind: DeliveryKind.Bounced }),
            "Expected two distinct recipient delivery events.");
        await VerifySingleCaptureAsync(attemptId);
        Console.WriteLine($"{new Uri(apiClient.BaseAddress!, AttemptPath(attemptId))} accepted once with two recipient events");
    }

    private async Task VerifyDeliveryCallbackAsync<TCallback>(TCallback callback)
    {
        using var firstResponse = await apiClient.PostAsJsonAsync("/delivery-events", callback, AuditJson.Options);
        Require((await ReadAsync<JsonObject>(firstResponse))["appended"]?.GetValue<bool>() == true,
            "Expected the first callback to append a delivery event.");

        using var retryResponse = await apiClient.PostAsJsonAsync("/delivery-events", callback, AuditJson.Options);
        Require((await ReadAsync<JsonObject>(retryResponse))["appended"]?.GetValue<bool>() == false,
            "Expected the repeated callback to reuse the original event.");
    }

    private async Task VerifyRedactionAsync(EmailMessageInput receiptMessage)
    {
        const string code = "482913";
        using var previewResponse = await apiClient.PostAsJsonAsync("/preview", new
        {
            templateKey = "account/password-reset",
            model = new { customer_name = "Pat", reset_link = "https://shop.demo.invalid/reset?t=s3cr3t-token", one_time_code = code },
            sensitiveKeys = new[] { "reset_link", "one_time_code" }
        });
        var content = await ReadAsync<TemplateRenderResult>(previewResponse);
        Require(content.TextBody?.Contains(code) == true && content.Redacted?.TextBody?.Contains("[REDACTED]") == true &&
            content.Redacted.TextBody.Contains(code) == false, "Expected the preview to hold the secret and a redacted copy.");

        var attemptId = await AllocateAttemptIdAsync();
        using var response = await SubmitAsync(attemptId, receiptMessage with { Content = content });
        var submission = await ReadAsync<EmailSubmissionResult>(response);
        Require(submission.Attempt.Status == SubmissionStatus.Accepted && submission.OutcomePersisted, "Expected the reset email to be accepted.");
        var audit = await GetAuditAsync(attemptId);
        var stored = AuditJson.Write(audit.Attempt.Message);
        Require(!stored.Contains(code) && !stored.Contains("s3cr3t-token") && stored.Contains("[REDACTED]"),
            "The stored copy must hold the placeholder and no secret.");

        var searchQuery = Uri.EscapeDataString($"message-id:{attemptId:D}@sharpmail.invalid");
        using var inboxResponse = await inboxClient.GetAsync($"/api/v1/search?query={searchQuery}");
        var captured = await ReadAsync<JsonObject>(inboxResponse);
        var messageId = captured["messages"]![0]!["ID"]!.GetValue<string>();
        var body = await inboxClient.GetStringAsync($"/api/v1/message/{messageId}");
        Require(body.Contains(code) && body.Contains("s3cr3t-token"), "The recipient must receive the real secret.");
        Console.WriteLine($"{new Uri(apiClient.BaseAddress!, AttemptPath(attemptId))} delivered the secret and stored only a placeholder");
    }

    private async Task VerifySmtpRejectionAsync(EmailMessageInput receiptMessage)
    {
        var attemptId = await AllocateAttemptIdAsync();
        // The Mailpit fixture rejects recipients outside @demo.invalid.
        var rejectedMessage = receiptMessage with { To = [new("rejected@example.test")], Cc = [], Bcc = [] };
        using var response = await SubmitAsync(attemptId, rejectedMessage);
        var submission = await ReadAsync<EmailSubmissionResult>(response);
        var audit = await GetAuditAsync(attemptId);
        Require(submission.OutcomePersisted && audit.Attempt.Status == SubmissionStatus.Failed &&
            audit.Attempt.AcceptedBySdkAtUtc is null && audit.Attempt.FailureCode is not null,
            "Expected a persisted SMTP rejection with a failure code and no acceptance timestamp.");
        Console.WriteLine($"{new Uri(apiClient.BaseAddress!, AttemptPath(attemptId))} recorded an SMTP rejection");
    }

    private async Task VerifyConcurrentSubmissionsAsync(EmailMessageInput receiptMessage)
    {
        var attemptId = await AllocateAttemptIdAsync();
        var competingSubjects = await Task.WhenAll(Enumerable.Range(1, 6).Select(async submissionNumber =>
        {
            var content = new TemplateRenderResult($"Concurrent receipt {submissionNumber}", null, "Plain receipt");
            using var response = await SubmitAsync(attemptId, receiptMessage with { Content = content });
            if (response.StatusCode == HttpStatusCode.Conflict)
            {
                return null;
            }

            var submission = await ReadAsync<EmailSubmissionResult>(response);
            Require(submission.Attempt.Status == SubmissionStatus.Accepted && submission.OutcomePersisted,
                "Expected the winning submission to persist SMTP acceptance.");
            return content.Subject;
        }));

        var winningSubject = competingSubjects.OfType<string>().Single();
        var audit = await GetAuditAsync(attemptId);
        Require(audit.Attempt.Message.Content.Subject == winningSubject,
            "The stored subject must match the winning submission.");
        await VerifySingleCaptureAsync(attemptId);
        Console.WriteLine($"{new Uri(apiClient.BaseAddress!, AttemptPath(attemptId))} accepted one of six competing submissions");
    }

    private async Task<Guid> AllocateAttemptIdAsync()
    {
        using var response = await apiClient.PostAsync("/attempt-ids", content: null);
        var allocatedAttempt = await ReadAsync<JsonObject>(response);
        return allocatedAttempt["attemptId"]?.GetValue<Guid>()
            ?? throw new InvalidDataException("The API response did not contain an attempt ID.");
    }

    private Task<HttpResponseMessage> SubmitAsync(Guid attemptId, EmailMessageInput message) =>
        apiClient.PutAsJsonAsync(AttemptPath(attemptId), new { correlationId = "order-42", message }, AuditJson.Options);

    private async Task<EmailAuditResult> GetAuditAsync(Guid attemptId)
    {
        using var response = await apiClient.GetAsync(AttemptPath(attemptId));
        return await ReadAsync<EmailAuditResult>(response);
    }

    private async Task VerifySingleCaptureAsync(Guid attemptId)
    {
        var searchQuery = Uri.EscapeDataString($"message-id:{attemptId:D}@sharpmail.invalid");
        using var response = await inboxClient.GetAsync($"/api/v1/search?query={searchQuery}");
        var searchResult = await ReadAsync<JsonObject>(response);
        Require(searchResult["messages_count"]?.GetValue<int>() == 1, $"Expected one captured message for {attemptId}.");
    }

    private static string AttemptPath(Guid attemptId) => $"/attempts/{attemptId:D}";

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) where T : class
    {
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync();
            throw new HttpRequestException($"{response.RequestMessage?.RequestUri} returned {(int)response.StatusCode}. {errorBody}");
        }

        return await response.Content.ReadFromJsonAsync<T>(AuditJson.Options)
            ?? throw new InvalidDataException($"Empty response from {response.RequestMessage?.RequestUri}.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
