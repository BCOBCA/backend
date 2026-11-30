using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class MarketplaceFinanceAuditTrail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "OffsetAmount",
                table: "ShopLedgerEntries",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceId",
                table: "ShopLedgerEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ActualConfirmedAt",
                table: "ShippingCharges",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "CollectedCodAmount",
                table: "Shipments",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosedAt",
                table: "Refunds",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PlatformFeeRateSnapshot",
                table: "Orders",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SponsorStandardShipping",
                table: "MarketplaceFinanceConfigurations",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "DetailsJson",
                table: "CarrierReconciliations",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<Guid>(
                name: "ActorAccountId",
                table: "AfterSalesEvents",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<decimal>(
                name: "ReversedAmount",
                table: "AffiliateCommissions",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "CarrierChargeAllocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ReconciliationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ShippingChargeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarrierChargeAllocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CarrierChargeAllocations_CarrierReconciliations_Reconciliat~",
                        column: x => x.ReconciliationId,
                        principalTable: "CarrierReconciliations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierChargeAllocations_ShippingCharges_ShippingChargeId",
                        column: x => x.ShippingChargeId,
                        principalTable: "ShippingCharges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SettlementRefundAllocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RefundId = table.Column<Guid>(type: "uuid", nullable: false),
                    SettlementId = table.Column<Guid>(type: "uuid", nullable: false),
                    GrossAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    FeeAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    NetAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SettlementRefundAllocations", x => x.Id);
                    table.CheckConstraint("CK_SettlementRefundAllocation_Amounts", "\"GrossAmount\" >= 0 AND \"FeeAmount\" >= 0 AND \"NetAmount\" >= 0 AND \"GrossAmount\" = \"FeeAmount\" + \"NetAmount\"");
                    table.ForeignKey(
                        name: "FK_SettlementRefundAllocations_Refunds_RefundId",
                        column: x => x.RefundId,
                        principalTable: "Refunds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SettlementRefundAllocations_SellerSettlements_SettlementId",
                        column: x => x.SettlementId,
                        principalTable: "SellerSettlements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.UpdateData(
                table: "MarketplaceFinanceConfigurations",
                keyColumn: "Id",
                keyValue: new Guid("d3116674-d1e5-4497-9ae0-e788203c4621"),
                column: "SponsorStandardShipping",
                value: true);

            migrationBuilder.CreateIndex(
                name: "IX_CarrierChargeAllocations_ReconciliationId_ShippingChargeId",
                table: "CarrierChargeAllocations",
                columns: new[] { "ReconciliationId", "ShippingChargeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CarrierChargeAllocations_ShippingChargeId",
                table: "CarrierChargeAllocations",
                column: "ShippingChargeId");

            migrationBuilder.CreateIndex(
                name: "IX_SettlementRefundAllocations_RefundId_SettlementId",
                table: "SettlementRefundAllocations",
                columns: new[] { "RefundId", "SettlementId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SettlementRefundAllocations_SettlementId",
                table: "SettlementRefundAllocations",
                column: "SettlementId");
            // Backfill only timestamps supported by existing delivery/history evidence.
            // Legacy COMPLETED remains compatible; no bank receipt or wallet credit is invented.
            migrationBuilder.Sql("""
                UPDATE "Orders" o SET "DeliveredAt" = COALESCE(
                  (SELECT MAX(LEAST(s."DeliveredAt", (SELECT MIN(e."OccurredAt") FROM "ShipmentEvents" e
                     WHERE e."ShipmentId" = s."Id" AND e."Status" IN ('DELIVERED','delivered'))))
                   FROM "Shipments" s WHERE s."OrderId" = o."Id" AND s."Status" IN ('DELIVERED','delivered')),
                  o."CompletedAt")
                WHERE o."DeliveredAt" IS NULL AND o."Status" IN ('COMPLETED','DELIVERED');
                UPDATE "Orders" SET "ProtectionExpiresAt" = "DeliveredAt" + INTERVAL '7 days'
                WHERE "ProtectionExpiresAt" IS NULL AND "DeliveredAt" IS NOT NULL;
                UPDATE "Refunds" SET "ClosedAt" = "CompletedAt" WHERE "Status" = 'COMPLETED';
                UPDATE "Refunds" r SET "ClosedAt" = COALESCE(
                    (SELECT MIN(a."CreatedAt") FROM "AuditLogs" a WHERE a."EntityId" = r."Id" AND a."Action" = 'REFUND_REJECTED'),r."CreatedAt")
                WHERE r."Status" = 'REJECTED' AND r."ClosedAt" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CarrierChargeAllocations");

            migrationBuilder.DropTable(
                name: "SettlementRefundAllocations");

            migrationBuilder.DropColumn(
                name: "OffsetAmount",
                table: "ShopLedgerEntries");

            migrationBuilder.DropColumn(
                name: "SourceId",
                table: "ShopLedgerEntries");

            migrationBuilder.DropColumn(
                name: "ActualConfirmedAt",
                table: "ShippingCharges");

            migrationBuilder.DropColumn(
                name: "CollectedCodAmount",
                table: "Shipments");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "PlatformFeeRateSnapshot",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "SponsorStandardShipping",
                table: "MarketplaceFinanceConfigurations");

            migrationBuilder.DropColumn(
                name: "DetailsJson",
                table: "CarrierReconciliations");

            migrationBuilder.DropColumn(
                name: "ReversedAmount",
                table: "AffiliateCommissions");

            migrationBuilder.AlterColumn<Guid>(
                name: "ActorAccountId",
                table: "AfterSalesEvents",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
