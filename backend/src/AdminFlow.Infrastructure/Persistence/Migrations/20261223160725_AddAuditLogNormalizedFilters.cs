using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdminFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditLogNormalizedFilters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ActionNormalized",
                table: "AuditEntries",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "EntityTypeNormalized",
                table: "AuditEntries",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql(
                "UPDATE [AuditEntries] SET [ActionNormalized] = LOWER([Action]), [EntityTypeNormalized] = LOWER([EntityType]);");

            migrationBuilder.DropIndex(
                name: "IX_AuditEntries_Action_OccurredAtUtc_Id",
                table: "AuditEntries");

            migrationBuilder.DropIndex(
                name: "IX_AuditEntries_EntityType_OccurredAtUtc_Id",
                table: "AuditEntries");

            migrationBuilder.CreateIndex(
                name: "IX_AuditEntries_ActionNormalized_OccurredAtUtc_Id",
                table: "AuditEntries",
                columns: new[] { "ActionNormalized", "OccurredAtUtc", "Id" },
                descending: new[] { false, true, true })
                .Annotation("SqlServer:Include", new[] { "EntityTypeNormalized" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEntries_EntityTypeNormalized_OccurredAtUtc_Id",
                table: "AuditEntries",
                columns: new[] { "EntityTypeNormalized", "OccurredAtUtc", "Id" },
                descending: new[] { false, true, true })
                .Annotation("SqlServer:Include", new[] { "ActionNormalized" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AuditEntries_ActionNormalized_OccurredAtUtc_Id",
                table: "AuditEntries");

            migrationBuilder.DropIndex(
                name: "IX_AuditEntries_EntityTypeNormalized_OccurredAtUtc_Id",
                table: "AuditEntries");

            migrationBuilder.DropColumn(
                name: "ActionNormalized",
                table: "AuditEntries");

            migrationBuilder.DropColumn(
                name: "EntityTypeNormalized",
                table: "AuditEntries");

            migrationBuilder.CreateIndex(
                name: "IX_AuditEntries_Action_OccurredAtUtc_Id",
                table: "AuditEntries",
                columns: new[] { "Action", "OccurredAtUtc", "Id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEntries_EntityType_OccurredAtUtc_Id",
                table: "AuditEntries",
                columns: new[] { "EntityType", "OccurredAtUtc", "Id" },
                descending: new[] { false, true, true });
        }
    }
}
