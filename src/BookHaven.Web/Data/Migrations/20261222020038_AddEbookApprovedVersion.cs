using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookHaven.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEbookApprovedVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApprovedOriginalName",
                table: "EbookFiles",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ApprovedSizeBytes",
                table: "EbookFiles",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ApprovedStoredName",
                table: "EbookFiles",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ApprovedOriginalName",
                table: "EbookFiles");

            migrationBuilder.DropColumn(
                name: "ApprovedSizeBytes",
                table: "EbookFiles");

            migrationBuilder.DropColumn(
                name: "ApprovedStoredName",
                table: "EbookFiles");
        }
    }
}
