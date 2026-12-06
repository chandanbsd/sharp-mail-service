using SharpMail.Data.Models;

namespace SharpMail.Tests.Support;

internal static class Samples
{
    public static EmailMessageInput Message(string subject = "Hello", string to = "to@example.com") =>
        new EmailMessageInput(new("sender@example.com", "Sender"), [new(to)], [new("cc@example.com")], [], null, new(subject, "<p>hi</p>", "hi")).Normalize();
}
