using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class HardenWalletReturns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReturnShipments_RefundId",
                table: "ReturnShipments");

            migrationBuilder.AddColumn<int>(
                name: "AttemptNumber",
                table: "ReturnShipments",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StageDueAt",
                table: "Refunds",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "Refunds" r SET "StageDueAt" = CASE
                    WHEN "ReturnStage" IN ('WAITING_SHOP', 'WAITING_SHOP_CONFIRM', 'WAITING_RETURN') THEN "ShopResponseDueAt"
                    WHEN "ReturnStage" IN ('RECEIVED', 'INSPECTING') AND "ReturnReceivedAt" IS NOT NULL
                        THEN "ReturnReceivedAt" + make_interval(hours => (SELECT "ShopResponseHours" FROM "MarketplaceFinanceConfigurations" LIMIT 1))
                    ELSE NULL END
                WHERE r."Status" = 'PENDING';
                UPDATE "Refunds" SET "ReturnStage" = 'ESCALATED', "StageDueAt" = NULL
                    WHERE "Status" = 'PENDING' AND "ReturnStage" IN ('RECEIVED', 'INSPECTING') AND "ReturnReceivedAt" IS NULL;
                UPDATE "Refunds" SET "ReturnStage" = 'ESCALATED', "StageDueAt" = NULL
                    WHERE "Status" = 'PENDING' AND "ReturnStage" IN ('RETURN_CREATING', 'WAITING_PICKUP');
                UPDATE "ReturnShipments" SET "Status" = 'RECONCILE_REQUIRED', "NextAttemptAt" = CURRENT_TIMESTAMP,
                    "FailureReason" = 'Legacy carrier failure requires verification before a replacement waybill.'
                    WHERE "Status" = 'FAILED';
                """);

            migrationBuilder.CreateIndex(
                name: "IX_ReturnShipments_ActiveRefund",
                table: "ReturnShipments",
                column: "RefundId",
                unique: true,
                filter: "\"Status\" NOT IN ('DELIVERED', 'CANCELLED', 'FAILED')");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnShipments_RefundId_AttemptNumber",
                table: "ReturnShipments",
                columns: new[] { "RefundId", "AttemptNumber" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReturnShipment_Attempt",
                table: "ReturnShipments",
                sql: "\"AttemptNumber\" > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "ReturnShipments" GROUP BY "RefundId" HAVING COUNT(*) > 1) THEN
                        RAISE EXCEPTION 'Cannot remove return waybill history: multiple attempts exist. Restore an approved backup instead.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropIndex(
                name: "IX_ReturnShipments_ActiveRefund",
                table: "ReturnShipments");

            migrationBuilder.DropIndex(
                name: "IX_ReturnShipments_RefundId_AttemptNumber",
                table: "ReturnShipments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ReturnShipment_Attempt",
                table: "ReturnShipments");

            migrationBuilder.DropColumn(
                name: "AttemptNumber",
                table: "ReturnShipments");

            migrationBuilder.DropColumn(
                name: "StageDueAt",
                table: "Refunds");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnShipments_RefundId",
                table: "ReturnShipments",
                column: "RefundId",
                unique: true);
        }
    }
}
