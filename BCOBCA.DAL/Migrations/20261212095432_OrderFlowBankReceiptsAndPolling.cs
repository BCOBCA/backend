using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class OrderFlowBankReceiptsAndPolling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastStatusCheckedAt",
                table: "Shipments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NextStatusCheckAt",
                table: "Shipments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "Shipments" SET "NextStatusCheckAt" = CURRENT_TIMESTAMP
                WHERE "Carrier" = 'GHN' AND "GhnShopId" > 0 AND "TrackingCode" <> ''
                    AND "Status" NOT IN ('delivered', 'DELIVERED', 'returned', 'RETURNED', 'cancel', 'CANCELLED', 'lost', 'damage', 'scrap');
                """);

            migrationBuilder.AddColumn<Guid>(
                name: "OnlineBankReceiptId",
                table: "Refunds",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "ActorAccountId",
                table: "PlatformReceipts",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "OnlineBankReceiptId",
                table: "PlatformReceipts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OnlineBankReceipts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Provider = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    BankReference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckoutGroupId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    BankOccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PostedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EvidenceJson = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OnlineBankReceipts", x => x.Id);
                    table.CheckConstraint("CK_OnlineBankReceipt_Amount", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_OnlineBankReceipts_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OnlineBankReceipts_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Shipments_NextStatusCheckAt",
                table: "Shipments",
                column: "NextStatusCheckAt");

            migrationBuilder.CreateIndex(
                name: "IX_Refunds_OnlineBankReceiptId",
                table: "Refunds",
                column: "OnlineBankReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformReceipts_OnlineBankReceiptId_PaymentId",
                table: "PlatformReceipts",
                columns: new[] { "OnlineBankReceiptId", "PaymentId" },
                unique: true,
                filter: "\"OnlineBankReceiptId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OnlineBankReceipts_CheckoutGroupId",
                table: "OnlineBankReceipts",
                column: "CheckoutGroupId");

            migrationBuilder.CreateIndex(
                name: "IX_OnlineBankReceipts_PaymentId",
                table: "OnlineBankReceipts",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_OnlineBankReceipts_PostedAt",
                table: "OnlineBankReceipts",
                column: "PostedAt");

            migrationBuilder.CreateIndex(
                name: "IX_OnlineBankReceipts_Provider_BankReference",
                table: "OnlineBankReceipts",
                columns: new[] { "Provider", "BankReference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OnlineBankReceipts_UserId",
                table: "OnlineBankReceipts",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_PlatformReceipts_OnlineBankReceipts_OnlineBankReceiptId",
                table: "PlatformReceipts",
                column: "OnlineBankReceiptId",
                principalTable: "OnlineBankReceipts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Refunds_OnlineBankReceipts_OnlineBankReceiptId",
                table: "Refunds",
                column: "OnlineBankReceiptId",
                principalTable: "OnlineBankReceipts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "OnlineBankReceipts") OR EXISTS (SELECT 1 FROM "PlatformReceipts" WHERE "ActorAccountId" IS NULL) THEN
                        RAISE EXCEPTION 'Cannot discard verified bank history. Use an approved backup and reconciliation rollback.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_PlatformReceipts_OnlineBankReceipts_OnlineBankReceiptId",
                table: "PlatformReceipts");

            migrationBuilder.DropForeignKey(
                name: "FK_Refunds_OnlineBankReceipts_OnlineBankReceiptId",
                table: "Refunds");

            migrationBuilder.DropTable(
                name: "OnlineBankReceipts");

            migrationBuilder.DropIndex(
                name: "IX_Shipments_NextStatusCheckAt",
                table: "Shipments");

            migrationBuilder.DropIndex(
                name: "IX_Refunds_OnlineBankReceiptId",
                table: "Refunds");

            migrationBuilder.DropIndex(
                name: "IX_PlatformReceipts_OnlineBankReceiptId_PaymentId",
                table: "PlatformReceipts");

            migrationBuilder.DropColumn(
                name: "LastStatusCheckedAt",
                table: "Shipments");

            migrationBuilder.DropColumn(
                name: "NextStatusCheckAt",
                table: "Shipments");

            migrationBuilder.DropColumn(
                name: "OnlineBankReceiptId",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "OnlineBankReceiptId",
                table: "PlatformReceipts");

            migrationBuilder.AlterColumn<Guid>(
                name: "ActorAccountId",
                table: "PlatformReceipts",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
