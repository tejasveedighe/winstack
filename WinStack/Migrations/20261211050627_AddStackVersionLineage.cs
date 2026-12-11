using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WinStack.Migrations
{
    /// <inheritdoc />
    public partial class AddStackVersionLineage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "VersionNumber",
                table: "Stacks",
                type: "INTEGER",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<Guid>(
                name: "VersionRootId",
                table: "Stacks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Stacks_VersionRootId_VersionNumber",
                table: "Stacks",
                columns: new[] { "VersionRootId", "VersionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Stacks_VersionRootId_VersionNumber",
                table: "Stacks");

            migrationBuilder.DropColumn(
                name: "VersionNumber",
                table: "Stacks");

            migrationBuilder.DropColumn(
                name: "VersionRootId",
                table: "Stacks");
        }
    }
}
