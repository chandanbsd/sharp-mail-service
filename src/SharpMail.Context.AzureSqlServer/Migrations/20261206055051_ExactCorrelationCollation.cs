using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SharpMail.Context.AzureSqlServer.Migrations;

/// <inheritdoc />
public partial class _20261206055051_ExactCorrelationCollation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "CorrelationId",
            table: "SharpMailAttempts",
            type: "nvarchar(256)",
            maxLength: 256,
            nullable: true,
            collation: "Latin1_General_100_BIN2",
            oldClrType: typeof(string),
            oldType: "nvarchar(256)",
            oldMaxLength: 256,
            oldNullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "CorrelationId",
            table: "SharpMailAttempts",
            type: "nvarchar(256)",
            maxLength: 256,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(256)",
            oldMaxLength: 256,
            oldNullable: true,
            oldCollation: "Latin1_General_100_BIN2");
    }
}
