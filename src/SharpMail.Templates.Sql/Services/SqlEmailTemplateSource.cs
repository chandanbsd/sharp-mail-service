using System.Data;
using System.Data.Common;
using SharpMail.Templates.Interfaces;
using SharpMail.Templates.Models;

namespace SharpMail.Templates.Sql.Services;

/// <summary>
/// Reads SharpMailTemplates rows with unique TemplateKey, required Subject and nullable HtmlBody/TextBody columns.
/// The factory must return a new, closed connection; the source owns and disposes each returned connection.
/// The provider must support named @templateKey parameters (for example SQL Server or SQLite).
/// </summary>
public sealed class SqlEmailTemplateSource(Func<DbConnection> createConnection) : IEmailTemplateSource
{
    public async Task<EmailTemplate?> GetAsync(string templateKey, CancellationToken cancellationToken = default)
    {
        TemplateKey.Validate(templateKey);
        await using var connection = createConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT Subject, HtmlBody, TextBody FROM SharpMailTemplates WHERE TemplateKey = @templateKey";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@templateKey";
        parameter.DbType = DbType.String;
        parameter.Value = templateKey;
        command.Parameters.Add(parameter);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;
        var result = new EmailTemplate(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2));
        if (await reader.ReadAsync(cancellationToken))
            throw new InvalidDataException("Template keys must be unique.");
        return result;
    }
}
