using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WinStack.Migrations
{
    /// <inheritdoc />
    public partial class AddStacks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Stacks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    IsArchived = table.Column<bool>(type: "INTEGER", nullable: false),
                    RollOverPeriod = table.Column<int>(type: "INTEGER", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Deleted = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Stacks", x => x.Id);
                });

            // Wins has no dependent tables, so SQLite can replace it within the migration transaction.
            migrationBuilder.Sql("""
                INSERT INTO Stacks (Id, Name, CreatedAt, IsArchived, RollOverPeriod, UpdatedAt, Deleted)
                VALUES ('00000000-0000-0000-0000-000000000001', 'My wins', CURRENT_TIMESTAMP, 0, 0, CURRENT_TIMESTAMP, 0);

                CREATE TABLE WinsWithStack (
                    Id TEXT NOT NULL CONSTRAINT PK_Wins PRIMARY KEY,
                    Description TEXT NOT NULL,
                    Color TEXT NULL,
                    CreatedAt TEXT NOT NULL,
                    UpdatedAt TEXT NULL,
                    Deleted INTEGER NOT NULL,
                    StackId TEXT NOT NULL,
                    CONSTRAINT FK_Wins_Stacks_StackId FOREIGN KEY (StackId) REFERENCES Stacks (Id) ON DELETE RESTRICT
                );

                INSERT INTO WinsWithStack (Id, Description, Color, CreatedAt, UpdatedAt, Deleted, StackId)
                SELECT Id, Description, Color, CreatedAt, UpdatedAt, Deleted, '00000000-0000-0000-0000-000000000001'
                FROM Wins;

                DROP TABLE Wins;
                ALTER TABLE WinsWithStack RENAME TO Wins;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Wins_StackId_CreatedAt_Id",
                table: "Wins",
                columns: new[] { "StackId", "CreatedAt", "Id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "IX_Stacks_IsArchived",
                table: "Stacks",
                column: "IsArchived",
                unique: true,
                filter: "IsArchived = 0 AND Deleted = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE WinsWithoutStack (
                    Id TEXT NOT NULL CONSTRAINT PK_Wins PRIMARY KEY,
                    Description TEXT NOT NULL,
                    Color TEXT NULL,
                    CreatedAt TEXT NOT NULL,
                    UpdatedAt TEXT NULL,
                    Deleted INTEGER NOT NULL
                );

                INSERT INTO WinsWithoutStack (Id, Description, Color, CreatedAt, UpdatedAt, Deleted)
                SELECT Id, Description, Color, CreatedAt, UpdatedAt, Deleted FROM Wins;

                DROP TABLE Wins;
                ALTER TABLE WinsWithoutStack RENAME TO Wins;
                """);

            migrationBuilder.DropTable(name: "Stacks");

            migrationBuilder.CreateIndex(
                name: "IX_Wins_CreatedAt_Id",
                table: "Wins",
                columns: new[] { "CreatedAt", "Id" },
                descending: new[] { true, true });
        }
    }
}
