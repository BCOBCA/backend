using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class RemoveUnusedBrandCategoriesAndPointExpirations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BrandCategoryMappings");

            migrationBuilder.DropTable(
                name: "PointExpirations");

            migrationBuilder.DropTable(
                name: "BrandCategories");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BrandCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IconUrl = table.Column<string>(type: "text", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    Name = table.Column<string>(type: "varchar(150)", nullable: false),
                    Slug = table.Column<string>(type: "varchar(180)", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BrandCategories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PointExpirations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamptz", nullable: false),
                    MembershipId = table.Column<Guid>(type: "uuid", nullable: false),
                    PointTransactionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Points = table.Column<long>(type: "bigint", nullable: false),
                    ProcessedAt = table.Column<DateTimeOffset>(type: "timestamptz", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PointExpirations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PointExpirations_PointTransactions_PointTransactionId",
                        column: x => x.PointTransactionId,
                        principalTable: "PointTransactions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PointExpirations_UserMemberships_MembershipId",
                        column: x => x.MembershipId,
                        principalTable: "UserMemberships",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "BrandCategoryMappings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BrandCategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    BrandId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BrandCategoryMappings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BrandCategoryMappings_BrandCategories_BrandCategoryId",
                        column: x => x.BrandCategoryId,
                        principalTable: "BrandCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BrandCategoryMappings_Brands_BrandId",
                        column: x => x.BrandId,
                        principalTable: "Brands",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BrandCategoryMappings_BrandCategoryId",
                table: "BrandCategoryMappings",
                column: "BrandCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_BrandCategoryMappings_BrandId_BrandCategoryId",
                table: "BrandCategoryMappings",
                columns: new[] { "BrandId", "BrandCategoryId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PointExpirations_MembershipId",
                table: "PointExpirations",
                column: "MembershipId");

            migrationBuilder.CreateIndex(
                name: "IX_PointExpirations_PointTransactionId",
                table: "PointExpirations",
                column: "PointTransactionId",
                unique: true);
        }
    }
}
