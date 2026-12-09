using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace WinStack.Data.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261208000000_AddRegularWins")]
public sealed class AddRegularWins : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "RegularWins",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                Description = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_RegularWins", win => win.Id));
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("RegularWins");

    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        AppDbContextModelSnapshot.BuildRegularWinsModel(modelBuilder);
}
