using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdminFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFixedApprovalWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CurrentStep",
                table: "Transactions",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: true);

            // Existing rows start where the fixed chain assigns them: department
            // transactions go to the manager first, admin-created ones straight to
            // system-admin approval, and completed rows have no pending step.
            migrationBuilder.Sql(
                """
                UPDATE [Transactions]
                SET [CurrentStep] = CASE
                    WHEN [Status] = N'Submitted' AND [DepartmentId] IS NOT NULL THEN N'DepartmentManagerReview'
                    WHEN [Status] = N'Submitted' THEN N'SystemAdminApproval'
                    ELSE NULL
                END;
                """);

            migrationBuilder.CreateTable(
                name: "TransactionReviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TransactionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Step = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Decision = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ReviewerUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TransactionReviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TransactionReviews_Transactions_TransactionId",
                        column: x => x.TransactionId,
                        principalTable: "Transactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TransactionReviews_TransactionId_ReviewedAtUtc",
                table: "TransactionReviews",
                columns: new[] { "TransactionId", "ReviewedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TransactionReviews");

            migrationBuilder.DropColumn(
                name: "CurrentStep",
                table: "Transactions");
        }
    }
}
