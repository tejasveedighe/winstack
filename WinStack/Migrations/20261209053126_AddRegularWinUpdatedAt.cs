using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WinStack.Migrations
{
    /// <inheritdoc />
    public partial class AddRegularWinUpdatedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "RegularWins",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "RegularWins");
        }
    }
}
