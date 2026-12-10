using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WinStack.Migrations
{
    /// <inheritdoc />
    public partial class IndexStacksByCreation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Stacks_CreatedAt_Id",
                table: "Stacks",
                columns: new[] { "CreatedAt", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Stacks_CreatedAt_Id",
                table: "Stacks");
        }
    }
}
