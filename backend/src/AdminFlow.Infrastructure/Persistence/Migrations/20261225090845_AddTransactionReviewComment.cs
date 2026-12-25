using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AdminFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTransactionReviewComment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Comment",
                table: "TransactionReviews",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Comment",
                table: "TransactionReviews");
        }
    }
}
