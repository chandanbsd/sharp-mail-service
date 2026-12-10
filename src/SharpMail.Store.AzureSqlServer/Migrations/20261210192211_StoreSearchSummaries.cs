using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SharpMail.Store.AzureSqlServer.Migrations;

/// <inheritdoc />
public partial class _20261210192211_StoreSearchSummaries : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Summary",
            table: "SharpMailAttempts",
            type: "nvarchar(max)",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Summary",
            table: "SharpMailAttempts");
    }
}
