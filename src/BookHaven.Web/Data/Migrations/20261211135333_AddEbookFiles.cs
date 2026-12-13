using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookHaven.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEbookFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EbookFiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SkuId = table.Column<int>(type: "int", nullable: false),
                    StoredName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    OriginalName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    LicenseImageName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    UploadedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EbookFiles", x => x.Id);
                    table.CheckConstraint("CK_EbookFile_SizeBytes", "[SizeBytes] > 0");
                    table.ForeignKey(
                        name: "FK_EbookFiles_Skus_SkuId",
                        column: x => x.SkuId,
                        principalTable: "Skus",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EbookLicenses",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BuyerId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    SkuId = table.Column<int>(type: "int", nullable: false),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    GrantedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DownloadCount = table.Column<int>(type: "int", nullable: false),
                    IsRevoked = table.Column<bool>(type: "bit", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EbookLicenses", x => x.Id);
                    table.CheckConstraint("CK_EbookLicense_DownloadCount", "[DownloadCount] >= 0 AND [DownloadCount] <= 5");
                    table.ForeignKey(
                        name: "FK_EbookLicenses_AspNetUsers_BuyerId",
                        column: x => x.BuyerId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EbookLicenses_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EbookLicenses_Skus_SkuId",
                        column: x => x.SkuId,
                        principalTable: "Skus",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EbookFiles_SkuId",
                table: "EbookFiles",
                column: "SkuId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EbookLicenses_BuyerId_SkuId",
                table: "EbookLicenses",
                columns: new[] { "BuyerId", "SkuId" });

            migrationBuilder.CreateIndex(
                name: "IX_EbookLicenses_OrderId_SkuId",
                table: "EbookLicenses",
                columns: new[] { "OrderId", "SkuId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EbookLicenses_SkuId",
                table: "EbookLicenses",
                column: "SkuId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EbookFiles");

            migrationBuilder.DropTable(
                name: "EbookLicenses");
        }
    }
}
