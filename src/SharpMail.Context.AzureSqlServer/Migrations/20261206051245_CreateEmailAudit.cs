using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SharpMail.Context.AzureSqlServer.Migrations;

/// <inheritdoc />
public partial class _20261206051245_CreateEmailAudit : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SharpMailAttempts",
            columns: table => new
            {
                AttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Transport = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false, collation: "Latin1_General_100_BIN2"),
                ProviderMessageId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true, collation: "Latin1_General_100_BIN2"),
                Status = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                CorrelationId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Payload = table.Column<string>(type: "nvarchar(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SharpMailAttempts", x => x.AttemptId);
            });

        migrationBuilder.CreateTable(
            name: "SharpMailDeliveries",
            columns: table => new
            {
                AttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EventKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Payload = table.Column<string>(type: "nvarchar(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SharpMailDeliveries", x => new { x.AttemptId, x.EventKey });
                table.ForeignKey(
                    name: "FK_SharpMailDeliveries_SharpMailAttempts_AttemptId",
                    column: x => x.AttemptId,
                    principalTable: "SharpMailAttempts",
                    principalColumn: "AttemptId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "SharpMailRecipients",
            columns: table => new
            {
                AttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Address = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SharpMailRecipients", x => new { x.AttemptId, x.Address });
                table.ForeignKey(
                    name: "FK_SharpMailRecipients_SharpMailAttempts_AttemptId",
                    column: x => x.AttemptId,
                    principalTable: "SharpMailAttempts",
                    principalColumn: "AttemptId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SharpMailAttempts_CorrelationId",
            table: "SharpMailAttempts",
            column: "CorrelationId");

        migrationBuilder.CreateIndex(
            name: "IX_SharpMailAttempts_CreatedAtUtc",
            table: "SharpMailAttempts",
            column: "CreatedAtUtc");

        migrationBuilder.CreateIndex(
            name: "IX_SharpMailAttempts_Status_CreatedAtUtc",
            table: "SharpMailAttempts",
            columns: new[] { "Status", "CreatedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_SharpMailAttempts_Transport_ProviderMessageId",
            table: "SharpMailAttempts",
            columns: new[] { "Transport", "ProviderMessageId" });

        migrationBuilder.CreateIndex(
            name: "IX_SharpMailRecipients_Address",
            table: "SharpMailRecipients",
            column: "Address");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "SharpMailDeliveries");

        migrationBuilder.DropTable(
            name: "SharpMailRecipients");

        migrationBuilder.DropTable(
            name: "SharpMailAttempts");
    }
}
