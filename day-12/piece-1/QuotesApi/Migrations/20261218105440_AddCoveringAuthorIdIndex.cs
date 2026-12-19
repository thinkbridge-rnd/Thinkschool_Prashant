using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuotesApi.Migrations
{
    /// <inheritdoc />
    public partial class AddCoveringAuthorIdIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Hand-edited: "IF EXISTS" instead of DropIndex, because Day 11 Task 1 dropped this index
            // by hand (sql/02-before-drop-index.sql), and a plain DropIndex fails when it is missing.
            migrationBuilder.Sql("DROP INDEX IF EXISTS [IX_Quotes_AuthorId] ON [Quotes];");

            migrationBuilder.CreateIndex(
                name: "IX_Quotes_AuthorId_Covering",
                table: "Quotes",
                column: "AuthorId")
                .Annotation("SqlServer:Include", new[] { "CreatedAt", "OwnerId", "Text" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Quotes_AuthorId_Covering",
                table: "Quotes");

            migrationBuilder.CreateIndex(
                name: "IX_Quotes_AuthorId",
                table: "Quotes",
                column: "AuthorId");
        }
    }
}
