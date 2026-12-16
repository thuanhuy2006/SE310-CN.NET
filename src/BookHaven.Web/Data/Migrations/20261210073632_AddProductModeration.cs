using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookHaven.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProductModeration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ModerationNote",
                table: "Products",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ModerationStatus",
                table: "Products",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Approved");

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAt",
                table: "Products",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewedById",
                table: "Products",
                type: "nvarchar(450)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Products_ModerationStatus",
                table: "Products",
                column: "ModerationStatus");

            migrationBuilder.CreateIndex(
                name: "IX_Products_ReviewedById",
                table: "Products",
                column: "ReviewedById");

            migrationBuilder.AddForeignKey(
                name: "FK_Products_AspNetUsers_ReviewedById",
                table: "Products",
                column: "ReviewedById",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Products_AspNetUsers_ReviewedById",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_ModerationStatus",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_ReviewedById",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ModerationNote",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ModerationStatus",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ReviewedAt",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ReviewedById",
                table: "Products");
        }
    }
}
