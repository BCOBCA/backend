using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class LegacyVoucherFundingReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "FinanceReviewRequired",
                table: "Orders",
                type: "boolean",
                nullable: false,
                defaultValue: false);
            // Historic item discounts did not distinguish shop funding from platform funding.
            // Do not guess or reprice already paid money. Hold uncredited discounted orders
            // until an admin verifies original per-item funding with documentary evidence.
            migrationBuilder.Sql("""
                UPDATE "Orders" o SET "FinanceReviewRequired" = TRUE
                WHERE o."DiscountAmount" > 0 AND o."SettledAt" IS NULL
                  AND o."Status" NOT IN ('CANCELLED','REFUNDED')
                  AND NOT EXISTS (SELECT 1 FROM "SellerOrders" so JOIN "SellerSettlements" s ON s."SellerOrderId"=so."Id"
                                  WHERE so."OrderId"=o."Id" AND (s."Status"='PAID' OR s."SettledAt" IS NOT NULL));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FinanceReviewRequired",
                table: "Orders");
        }
    }
}
