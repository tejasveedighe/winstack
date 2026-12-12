using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WinStack.Migrations
{
    /// <inheritdoc />
    public partial class SeparateStackVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Reuse the old stack IDs as version IDs so every win keeps its history.
            migrationBuilder.Sql("""
                ALTER TABLE Stacks RENAME TO OldStacks;
                CREATE TABLE Stacks (
                    Id TEXT NOT NULL PRIMARY KEY, Name TEXT NOT NULL, CreatedAt TEXT NOT NULL,
                    IsArchived INTEGER NOT NULL, RollOverPeriod INTEGER NOT NULL,
                    UpdatedAt TEXT, Deleted INTEGER NOT NULL, ActiveStackVersionId TEXT NOT NULL,
                    RollOverAnchor TEXT NOT NULL
                );
                WITH Ranked AS (
                    SELECT *, ROW_NUMBER() OVER (
                        PARTITION BY COALESCE(VersionRootId, Id)
                        ORDER BY Deleted, IsArchived, VersionNumber DESC
                    ) AS Position FROM OldStacks
                )
                INSERT INTO Stacks
                SELECT root.Id, root.Name, root.CreatedAt, active.IsArchived, active.RollOverPeriod,
                       active.UpdatedAt, active.Deleted, active.Id, COALESCE(active.UpdatedAt, active.CreatedAt)
                FROM Ranked active JOIN OldStacks root ON root.Id = COALESCE(active.VersionRootId, active.Id)
                WHERE active.Position = 1;

                CREATE TABLE StackVersions (
                    Id TEXT NOT NULL PRIMARY KEY, StackId TEXT NOT NULL REFERENCES Stacks(Id) ON DELETE RESTRICT,
                    VersionNumber INTEGER NOT NULL, CreatedAt TEXT NOT NULL
                );
                INSERT INTO StackVersions
                SELECT Id, COALESCE(VersionRootId, Id), VersionNumber, CreatedAt FROM OldStacks;
                CREATE UNIQUE INDEX IX_StackVersions_StackId_VersionNumber ON StackVersions(StackId, VersionNumber);
                """);
            RebuildWins(migrationBuilder, "StackId", "StackVersionId", "StackVersions");
            migrationBuilder.Sql("DROP TABLE OldStacks;");
            CreateStackIndexes(migrationBuilder);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE Stacks RENAME TO Parents;
                CREATE TABLE Stacks (
                    Id TEXT NOT NULL PRIMARY KEY, Name TEXT NOT NULL, CreatedAt TEXT NOT NULL,
                    IsArchived INTEGER NOT NULL, RollOverPeriod INTEGER NOT NULL,
                    UpdatedAt TEXT, Deleted INTEGER NOT NULL, VersionNumber INTEGER NOT NULL DEFAULT 1,
                    VersionRootId TEXT
                );
                INSERT INTO Stacks
                SELECT v.Id, p.Name, v.CreatedAt, p.IsArchived OR v.Id <> p.ActiveStackVersionId,
                       p.RollOverPeriod, p.UpdatedAt, p.Deleted, v.VersionNumber, NULLIF(p.Id, v.Id)
                FROM StackVersions v JOIN Parents p ON p.Id = v.StackId;
                CREATE UNIQUE INDEX IX_Stacks_VersionRootId_VersionNumber ON Stacks(VersionRootId, VersionNumber);
                """);
            RebuildWins(migrationBuilder, "StackVersionId", "StackId", "Stacks");
            migrationBuilder.Sql("DROP TABLE StackVersions; DROP TABLE Parents;");
            CreateStackIndexes(migrationBuilder);
        }

        private static void CreateStackIndexes(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX IX_Stacks_IsArchived ON Stacks(IsArchived) WHERE IsArchived = 0 AND Deleted = 0;
                CREATE INDEX IX_Stacks_CreatedAt_Id ON Stacks(CreatedAt, Id);
                """);

        private static void RebuildWins(MigrationBuilder migrationBuilder, string oldKey, string newKey, string parent) =>
            migrationBuilder.Sql($"""
                CREATE TABLE NewWins (
                    Id TEXT NOT NULL PRIMARY KEY, Description TEXT NOT NULL, Color TEXT,
                    CreatedAt TEXT NOT NULL, UpdatedAt TEXT, Deleted INTEGER NOT NULL,
                    {newKey} TEXT NOT NULL REFERENCES {parent}(Id) ON DELETE RESTRICT
                );
                INSERT INTO NewWins SELECT Id, Description, Color, CreatedAt, UpdatedAt, Deleted, {oldKey} FROM Wins;
                DROP TABLE Wins;
                ALTER TABLE NewWins RENAME TO Wins;
                CREATE INDEX IX_Wins_{newKey}_CreatedAt_Id ON Wins({newKey}, CreatedAt DESC, Id DESC);
                """);
    }
}
