namespace SharpMail.Demo.Data.EmailTransport;

internal sealed record MailpitSmtpEndpoint(
    string Host,
    int Port);
