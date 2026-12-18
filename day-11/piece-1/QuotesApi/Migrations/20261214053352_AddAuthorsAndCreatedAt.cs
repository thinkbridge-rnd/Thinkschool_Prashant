using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuotesApi.Migrations
{
    /// <summary>
    /// Day 7 Piece 1: Quotes.Author (text) becomes an Authors table plus Quotes.AuthorId, and Quotes gets CreatedAt.
    /// Hand-edited: the generated version dropped Quotes.Author and set every AuthorId to 0, which loses
    /// the names and breaks the foreign key on any database that already has quotes. This one moves the
    /// names into Authors first and points each quote at its author.
    /// </summary>
    public partial class AddAuthorsAndCreatedAt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Authors",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Authors", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Authors_Name",
                table: "Authors",
                column: "Name",
                unique: true);

            // One author row per distinct name already in Quotes (deleted quotes included: they keep their author).
            migrationBuilder.Sql(
                "INSERT INTO [Authors] ([Name]) SELECT DISTINCT [Author] FROM [Quotes];");

            // Nullable first, filled from the join, then made required.
            migrationBuilder.AddColumn<int>(
                name: "AuthorId",
                table: "Quotes",
                type: "int",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE q SET q.[AuthorId] = a.[Id] FROM [Quotes] AS q INNER JOIN [Authors] AS a ON a.[Name] = q.[Author];");

            migrationBuilder.AlterColumn<int>(
                name: "AuthorId",
                table: "Quotes",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.DropColumn(
                name: "Author",
                table: "Quotes");

            // Existing quotes get the migration time; Id still orders them.
            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "Quotes",
                type: "datetime2",
                nullable: false,
                defaultValueSql: "SYSUTCDATETIME()");

            migrationBuilder.CreateIndex(
                name: "IX_Quotes_AuthorId_CreatedAt",
                table: "Quotes",
                columns: new[] { "AuthorId", "CreatedAt" },
                descending: new[] { false, true },
                filter: "[IsDeleted] = 0");

            migrationBuilder.AddForeignKey(
                name: "FK_Quotes_Authors_AuthorId",
                table: "Quotes",
                column: "AuthorId",
                principalTable: "Authors",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Put the names back on the quotes before Authors goes away.
            migrationBuilder.AddColumn<string>(
                name: "Author",
                table: "Quotes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE q SET q.[Author] = a.[Name] FROM [Quotes] AS q INNER JOIN [Authors] AS a ON a.[Id] = q.[AuthorId];");

            migrationBuilder.AlterColumn<string>(
                name: "Author",
                table: "Quotes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.DropForeignKey(
                name: "FK_Quotes_Authors_AuthorId",
                table: "Quotes");

            migrationBuilder.DropIndex(
                name: "IX_Quotes_AuthorId_CreatedAt",
                table: "Quotes");

            migrationBuilder.DropColumn(
                name: "AuthorId",
                table: "Quotes");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "Quotes");

            migrationBuilder.DropTable(
                name: "Authors");
        }
    }
}
