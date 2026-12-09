using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace WinStack.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261208000100_AddWinColor")]
public sealed class AddWinColor : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Color",
            table: "Wins",
            type: "TEXT",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "Color", table: "Wins");

    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        AppDbContextModelSnapshot.BuildWinColorModel(modelBuilder);
}
