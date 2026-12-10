using Microsoft.Data.SqlClient;
using SharpMail.Data.Interfaces;
using SharpMail.Data.Models;
using Xunit;

namespace SharpMail.Tests.Stores;

public sealed class SqlStoreTests : AuditStoreContract
{
    protected override Task<IEmailAuditStore?> CreateStoreAsync() => StoreEnvironment.SqlAsync();

    [Fact]
    public async Task Rows_written_before_the_summary_column_still_appear_in_search()
    {
        var store = await StoreAsync();
        var attempt = NewAttempt(correlation: "legacy-" + Guid.NewGuid().ToString("N"));
        await store.TryCreateAsync(attempt, Token);
        await using (var connection = new SqlConnection(StoreEnvironment.SqlConnectionString))
        {
            await connection.OpenAsync(Token);
            await using var command = connection.CreateCommand();
            command.CommandText = "UPDATE SharpMailAttempts SET Summary = NULL WHERE AttemptId = @id";
            command.Parameters.AddWithValue("@id", attempt.AttemptId);
            Assert.Equal(1, await command.ExecuteNonQueryAsync(Token));
        }

        var found = await store.SearchSummariesAsync(new AttemptQuery(attempt.CorrelationId).Normalize(), Token);
        Assert.Equivalent(AttemptSummary.From(attempt), Assert.Single(found), strict: true);
    }
}
