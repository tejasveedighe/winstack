using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WinStack.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class ActiveStackPerUser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Stacks_IsArchived",
                table: "Stacks");

            migrationBuilder.CreateIndex(
                name: "IX_Stacks_IsArchived",
                table: "Stacks",
                column: "IsArchived",
                unique: true,
                filter: "NOT \"IsArchived\" AND NOT \"Deleted\" AND \"UserId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Stacks_UserId",
                table: "Stacks",
                column: "UserId",
                unique: true,
                filter: "NOT \"IsArchived\" AND NOT \"Deleted\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Stacks_IsArchived",
                table: "Stacks");

            migrationBuilder.DropIndex(
                name: "IX_Stacks_UserId",
                table: "Stacks");

            migrationBuilder.CreateIndex(
                name: "IX_Stacks_IsArchived",
                table: "Stacks",
                column: "IsArchived",
                unique: true,
                filter: "NOT \"IsArchived\" AND NOT \"Deleted\"");
        }
    }
}
