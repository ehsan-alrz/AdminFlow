using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdminFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTransactionScopeIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Transactions_CreatedByUserId",
                table: "Transactions");

            migrationBuilder.DropIndex(
                name: "IX_Transactions_DepartmentId",
                table: "Transactions");

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_CreatedByUserId_CreatedAtUtc",
                table: "Transactions",
                columns: new[] { "CreatedByUserId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_DepartmentId_CreatedAtUtc",
                table: "Transactions",
                columns: new[] { "DepartmentId", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Transactions_CreatedByUserId_CreatedAtUtc",
                table: "Transactions");

            migrationBuilder.DropIndex(
                name: "IX_Transactions_DepartmentId_CreatedAtUtc",
                table: "Transactions");

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_CreatedByUserId",
                table: "Transactions",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Transactions_DepartmentId",
                table: "Transactions",
                column: "DepartmentId");
        }
    }
}
