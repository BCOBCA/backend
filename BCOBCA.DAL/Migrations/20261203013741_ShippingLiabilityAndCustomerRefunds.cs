using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class ShippingLiabilityAndCustomerRefunds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ShippingCharge_Amounts",
                table: "ShippingCharges");

            migrationBuilder.DropIndex(
                name: "IX_Refunds_PaymentId",
                table: "Refunds");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Refunds_Cash",
                table: "Refunds");

            migrationBuilder.AddColumn<decimal>(
                name: "ShippingDeductionAmount",
                table: "Refunds",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ShippingRefundAmount",
                table: "Refunds",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "ClosedFinancePeriods",
                columns: table => new
                {
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClosedByAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClosedFinancePeriods", x => x.Month);
                    table.CheckConstraint("CK_ClosedFinancePeriod_FirstDay", "EXTRACT(DAY FROM \"Month\") = 1");
                    table.ForeignKey(
                        name: "FK_ClosedFinancePeriods_Accounts_ClosedByAccountId",
                        column: x => x.ClosedByAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShippingChargeEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShippingChargeId = table.Column<Guid>(type: "uuid", nullable: false),
                    PreviousEventId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Reference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    PlatformCost = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ShopLiability = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CustomerLiability = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    UnassignedLiability = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CarrierLiability = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CustomerRecoveryAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Cause = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    CaseType = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    EvidenceReference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    DetailsJson = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShippingChargeEvents", x => x.Id);
                    table.CheckConstraint("CK_ShippingChargeEvent_Conservation", "\"Amount\" = \"PlatformCost\" + \"ShopLiability\" + \"CustomerLiability\" + \"UnassignedLiability\" + \"CarrierLiability\"");
                    table.ForeignKey(
                        name: "FK_ShippingChargeEvents_Accounts_ActorAccountId",
                        column: x => x.ActorAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShippingChargeEvents_ShippingChargeEvents_PreviousEventId",
                        column: x => x.PreviousEventId,
                        principalTable: "ShippingChargeEvents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShippingChargeEvents_ShippingCharges_ShippingChargeId",
                        column: x => x.ShippingChargeId,
                        principalTable: "ShippingCharges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_ShippingCharge_Amounts",
                table: "ShippingCharges",
                sql: "\"EstimatedAmount\" >= 0 AND (\"ActualAmount\" IS NULL OR \"ActualAmount\" >= 0) AND \"OffsetAmount\" >= 0 AND \"CashPaidAmount\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_Refunds_PaymentId",
                table: "Refunds",
                column: "PaymentId",
                unique: true,
                filter: "\"Status\" IN ('PENDING','APPROVED') AND \"Mode\" NOT IN ('SHIPPING_FEE_REFUND','RETURN_FEE_REFUND')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Refunds_Cash",
                table: "Refunds",
                sql: "(\"ActualCashAmount\" IS NULL AND \"RoundingDifference\" IS NULL) OR (\"ActualCashAmount\" IS NOT NULL AND \"RoundingDifference\" IS NOT NULL AND \"ActualCashAmount\" >= 0 AND trunc(\"ActualCashAmount\") = \"ActualCashAmount\" AND \"RoundingDifference\" = \"Amount\" - \"ShippingDeductionAmount\" - \"ActualCashAmount\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Refunds_ShippingDeduction",
                table: "Refunds",
                sql: "\"ShippingDeductionAmount\" >= 0 AND \"ShippingDeductionAmount\" <= \"Amount\"");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Refunds_ShippingRefund",
                table: "Refunds",
                sql: "\"ShippingRefundAmount\" >= 0 AND \"ShippingRefundAmount\" <= \"Amount\"");

            migrationBuilder.CreateIndex(
                name: "IX_ClosedFinancePeriods_ClosedByAccountId",
                table: "ClosedFinancePeriods",
                column: "ClosedByAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ClosedFinancePeriods_Reference",
                table: "ClosedFinancePeriods",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShippingChargeEvents_ActorAccountId",
                table: "ShippingChargeEvents",
                column: "ActorAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingChargeEvents_PreviousEventId",
                table: "ShippingChargeEvents",
                column: "PreviousEventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShippingChargeEvents_Reference",
                table: "ShippingChargeEvents",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShippingChargeEvents_ShippingChargeId",
                table: "ShippingChargeEvents",
                column: "ShippingChargeId",
                unique: true,
                filter: "\"Kind\" = 'BASELINE'");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingChargeEvents_ShippingChargeId_OccurredAt",
                table: "ShippingChargeEvents",
                columns: new[] { "ShippingChargeId", "OccurredAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ClosedFinancePeriods");

            migrationBuilder.DropTable(
                name: "ShippingChargeEvents");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ShippingCharge_Amounts",
                table: "ShippingCharges");

            migrationBuilder.DropIndex(
                name: "IX_Refunds_PaymentId",
                table: "Refunds");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Refunds_Cash",
                table: "Refunds");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Refunds_ShippingDeduction",
                table: "Refunds");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Refunds_ShippingRefund",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ShippingDeductionAmount",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ShippingRefundAmount",
                table: "Refunds");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ShippingCharge_Amounts",
                table: "ShippingCharges",
                sql: "\"EstimatedAmount\" >= 0 AND (\"ActualAmount\" IS NULL OR \"ActualAmount\" >= 0) AND \"OffsetAmount\" >= 0 AND \"CashPaidAmount\" >= 0 AND \"OffsetAmount\" + \"CashPaidAmount\" <= COALESCE(\"ActualAmount\",0)");

            migrationBuilder.CreateIndex(
                name: "IX_Refunds_PaymentId",
                table: "Refunds",
                column: "PaymentId",
                unique: true,
                filter: "\"Status\" IN ('PENDING','APPROVED')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Refunds_Cash",
                table: "Refunds",
                sql: "(\"ActualCashAmount\" IS NULL AND \"RoundingDifference\" IS NULL) OR (\"ActualCashAmount\" IS NOT NULL AND \"RoundingDifference\" IS NOT NULL AND \"ActualCashAmount\" >= 0 AND trunc(\"ActualCashAmount\") = \"ActualCashAmount\" AND \"RoundingDifference\" = \"Amount\" - \"ActualCashAmount\")");
        }
    }
}
