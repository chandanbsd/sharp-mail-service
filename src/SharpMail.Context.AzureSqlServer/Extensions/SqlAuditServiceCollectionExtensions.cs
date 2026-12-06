using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using SharpMail.Context.AzureSqlServer.DataContexts;
using SharpMail.Data.Extensions;
using SharpMail.Data.Interfaces;

namespace SharpMail.Context.AzureSqlServer.Extensions;

public static class SqlAuditServiceCollectionExtensions
{
    /// <summary>
    /// Stores audit records in SQL Server. Transient connection failures are retried by default;
    /// pass <paramref name="configure"/> to change that or any other SQL Server option.
    /// </summary>
    public static IServiceCollection AddSqlEmailAudit(
        this IServiceCollection services,
        string connectionString,
        Action<SqlServerDbContextOptionsBuilder>? configure = null)
    {
        services.EnsureNoAuditStore();
        var independent = new SqlConnectionStringBuilder(connectionString) { Enlist = false };
        return services.AddDbContextFactory<EmailAuditContext>(o => o.UseSqlServer(independent.ConnectionString,
                sql => { sql.EnableRetryOnFailure(); configure?.Invoke(sql); }))
            .AddSingleton<IEmailAuditDataContext, AzureSqlServerDataContext>();
    }
}
