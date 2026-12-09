using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace WinStack.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261208000200_AddRegularWinColor")]
public sealed class AddRegularWinColor : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Color",
            table: "RegularWins",
            type: "TEXT",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "Color", table: "RegularWins");

    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        AppDbContextModelSnapshot.BuildRegularWinColorModel(modelBuilder);
}
