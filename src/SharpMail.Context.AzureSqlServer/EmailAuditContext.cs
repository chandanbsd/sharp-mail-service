using Microsoft.EntityFrameworkCore;
using SharpMail.Context.AzureSqlServer.Entities;
using SharpMail.Data;

namespace SharpMail.Context.AzureSqlServer;

public sealed class EmailAuditContext(
    DbContextOptions<EmailAuditContext> options) : DbContext(options)
{
    /// <summary>Binary collation, so transport and provider message IDs compare exactly and still use their index.</summary>
    internal const string ExactCollation = "Latin1_General_100_BIN2";

    internal DbSet<EmailSubmission> Attempts => Set<EmailSubmission>();

    internal DbSet<RecipientDeliveryEvent> Deliveries => Set<RecipientDeliveryEvent>();

    internal DbSet<AttemptRecipient> Recipients => Set<AttemptRecipient>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var attempts = model.Entity<EmailSubmission>().ToTable("SharpMailAttempts");
        attempts.HasKey(a => a.AttemptId);
        attempts.Property(a => a.Transport).HasMaxLength(AuditLimits.MaxTransportLength).UseCollation(ExactCollation);
        attempts.Property(a => a.ProviderMessageId).HasMaxLength(AuditLimits.MaxProviderMessageIdLength).UseCollation(ExactCollation);
        attempts.Property(a => a.Status).HasMaxLength(16);
        attempts.Property(a => a.CorrelationId).HasMaxLength(AuditLimits.MaxCorrelationIdLength).UseCollation(ExactCollation);
        attempts.HasIndex(a => new { a.Transport, a.ProviderMessageId });
        attempts.HasIndex(a => new { a.Status, a.CreatedAtUtc });
        attempts.HasIndex(a => a.CreatedAtUtc);
        attempts.HasIndex(a => a.CorrelationId);
        var recipients = model.Entity<AttemptRecipient>().ToTable("SharpMailRecipients");
        recipients.HasKey(r => new { r.AttemptId, r.Address });
        recipients.Property(r => r.Address).HasMaxLength(320);
        recipients.HasIndex(r => r.Address);
        recipients.HasOne<EmailSubmission>().WithMany().HasForeignKey(r => r.AttemptId).OnDelete(DeleteBehavior.Cascade);
        var events = model.Entity<RecipientDeliveryEvent>().ToTable("SharpMailDeliveries");
        events.HasKey(e => new { e.AttemptId, e.EventKey });
        events.Property(e => e.EventKey).HasMaxLength(64);
        events.HasOne<EmailSubmission>().WithMany().HasForeignKey(e => e.AttemptId).OnDelete(DeleteBehavior.Cascade);
    }
}
