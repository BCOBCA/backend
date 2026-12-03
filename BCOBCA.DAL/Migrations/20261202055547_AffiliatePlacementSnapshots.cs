using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AffiliatePlacementSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AffiliateCommissionAmountSnapshot",
                table: "OrderItems",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AffiliateCommissionRateSnapshot",
                table: "OrderItems",
                type: "numeric(7,4)",
                precision: 7,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AffiliateRankNameSnapshot",
                table: "OrderItems",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AffiliateRankSnapshot",
                table: "OrderItems",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderItems_AffiliateSnapshot",
                table: "OrderItems",
                sql: "(\"AffiliateCommissionRateSnapshot\" IS NULL AND \"AffiliateCommissionAmountSnapshot\" IS NULL) OR (\"AffiliateCommissionRateSnapshot\" IS NOT NULL AND \"AffiliateCommissionAmountSnapshot\" IS NOT NULL AND \"AffiliateCommissionRateSnapshot\" BETWEEN 0 AND 1 AND \"AffiliateCommissionAmountSnapshot\" >= 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderItems_AffiliateSnapshot",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "AffiliateCommissionAmountSnapshot",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "AffiliateCommissionRateSnapshot",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "AffiliateRankNameSnapshot",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "AffiliateRankSnapshot",
                table: "OrderItems");
        }
    }
}
