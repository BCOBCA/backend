using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class MarketplaceFinanceProtection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Refunds_PaymentId",
                table: "Refunds");

            migrationBuilder.AddColumn<decimal>(
                name: "RefundedFee",
                table: "SellerSettlements",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "RefundedGross",
                table: "SellerSettlements",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "RefundedNet",
                table: "SellerSettlements",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SettledAt",
                table: "SellerSettlements",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EvidenceJson",
                table: "Refunds",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "FeeReversal",
                table: "Refunds",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Mode",
                table: "Refunds",
                type: "text",
                nullable: false,
                defaultValue: "LEGACY_FULL");

            migrationBuilder.AddColumn<string>(
                name: "ReturnCarrier",
                table: "Refunds",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReturnReceivedAt",
                table: "Refunds",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReturnStage",
                table: "Refunds",
                type: "text",
                nullable: false,
                defaultValue: "LEGACY");

            migrationBuilder.AddColumn<string>(
                name: "ReturnTrackingCode",
                table: "Refunds",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "ReversedPoints",
                table: "Refunds",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<decimal>(
                name: "SellerNetReversal",
                table: "Refunds",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ShopResponse",
                table: "Refunds",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ShopResponseDueAt",
                table: "Refunds",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeliveredAt",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ProtectionExpiresAt",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SettledAt",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CarrierReconciliations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    BankReference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Carrier = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Note = table.Column<string>(type: "text", nullable: false),
                    CodAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    FeeOffset = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CashReceived = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Difference = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarrierReconciliations", x => x.Id);
                    table.CheckConstraint("CK_CarrierReconciliation_Amounts", "\"CodAmount\" >= 0 AND \"FeeOffset\" >= 0 AND \"CashReceived\" >= 0 AND \"FeeOffset\" <= \"CodAmount\"");
                    table.ForeignKey(
                        name: "FK_CarrierReconciliations_Accounts_ActorAccountId",
                        column: x => x.ActorAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MarketplaceFinanceConfigurations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShopResponseHours = table.Column<int>(type: "integer", nullable: false),
                    MinimumWithdrawal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    MaximumWithdrawal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarketplaceFinanceConfigurations", x => x.Id);
                    table.CheckConstraint("CK_MarketplaceFinanceConfiguration", "\"ShopResponseHours\" BETWEEN 1 AND 168 AND \"MinimumWithdrawal\" > 0 AND \"MaximumWithdrawal\" >= \"MinimumWithdrawal\"");
                });

            migrationBuilder.CreateTable(
                name: "OrderComplaints",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    RefundId = table.Column<Guid>(type: "uuid", nullable: true),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Subject = table.Column<string>(type: "text", nullable: false),
                    EvidenceJson = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Resolution = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderComplaints", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderComplaints_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrderComplaints_Refunds_RefundId",
                        column: x => x.RefundId,
                        principalTable: "Refunds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrderComplaints_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RefundLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RefundId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefundLines", x => x.Id);
                    table.CheckConstraint("CK_RefundLine_Amounts", "\"Quantity\" > 0 AND \"Amount\" >= 0");
                    table.ForeignKey(
                        name: "FK_RefundLines_OrderItems_OrderItemId",
                        column: x => x.OrderItemId,
                        principalTable: "OrderItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RefundLines_Refunds_RefundId",
                        column: x => x.RefundId,
                        principalTable: "Refunds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShippingCharges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShipmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: true),
                    Kind = table.Column<string>(type: "text", nullable: false),
                    Payer = table.Column<string>(type: "text", nullable: false),
                    Reference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    EstimatedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ActualAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    OffsetAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CashPaidAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShippingCharges", x => x.Id);
                    table.CheckConstraint("CK_ShippingCharge_Amounts", "\"EstimatedAmount\" >= 0 AND (\"ActualAmount\" IS NULL OR \"ActualAmount\" >= 0) AND \"OffsetAmount\" >= 0 AND \"CashPaidAmount\" >= 0 AND \"OffsetAmount\" + \"CashPaidAmount\" <= COALESCE(\"ActualAmount\",0)");
                    table.ForeignKey(
                        name: "FK_ShippingCharges_Shipments_ShipmentId",
                        column: x => x.ShipmentId,
                        principalTable: "Shipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShippingCharges_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShopLedgerEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                    Type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Reference = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CashAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShopLedgerEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShopLedgerEntries_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ShopLedgerEntries_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ShopWithdrawals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    BankName = table.Column<string>(type: "text", nullable: false),
                    MaskedAccountNumber = table.Column<string>(type: "text", nullable: false),
                    DetailsEncrypted = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    TransferReference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShopWithdrawals", x => x.Id);
                    table.CheckConstraint("CK_ShopWithdrawal_Amounts", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_ShopWithdrawals_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlatformReceipts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReconciliationId = table.Column<Guid>(type: "uuid", nullable: true),
                    Source = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Reference = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CashAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    OffsetAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformReceipts", x => x.Id);
                    table.CheckConstraint("CK_PlatformReceipt_Amounts", "\"Amount\" > 0 AND \"CashAmount\" >= 0 AND \"OffsetAmount\" >= 0 AND \"Amount\" = \"CashAmount\" + \"OffsetAmount\"");
                    table.ForeignKey(
                        name: "FK_PlatformReceipts_Accounts_ActorAccountId",
                        column: x => x.ActorAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformReceipts_CarrierReconciliations_ReconciliationId",
                        column: x => x.ReconciliationId,
                        principalTable: "CarrierReconciliations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformReceipts_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AfterSalesEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                    RefundId = table.Column<Guid>(type: "uuid", nullable: true),
                    ComplaintId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "text", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AfterSalesEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AfterSalesEvents_Accounts_ActorAccountId",
                        column: x => x.ActorAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AfterSalesEvents_OrderComplaints_ComplaintId",
                        column: x => x.ComplaintId,
                        principalTable: "OrderComplaints",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AfterSalesEvents_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AfterSalesEvents_Refunds_RefundId",
                        column: x => x.RefundId,
                        principalTable: "Refunds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "MarketplaceFinanceConfigurations",
                columns: new[] { "Id", "MaximumWithdrawal", "MinimumWithdrawal", "Revision", "ShopResponseHours", "UpdatedAt" },
                values: new object[] { new Guid("d3116674-d1e5-4497-9ae0-e788203c4621"), 50000000m, 50000m, new Guid("9cb9bd15-e718-4496-97a4-e1c6e8a003ba"), 24, null });

            migrationBuilder.CreateIndex(
                name: "IX_Refunds_PaymentId",
                table: "Refunds",
                column: "PaymentId",
                unique: true,
                filter: "\"Status\" IN ('PENDING','APPROVED')");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSalesEvents_ActorAccountId",
                table: "AfterSalesEvents",
                column: "ActorAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSalesEvents_ComplaintId",
                table: "AfterSalesEvents",
                column: "ComplaintId");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSalesEvents_OrderId_CreatedAt",
                table: "AfterSalesEvents",
                columns: new[] { "OrderId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AfterSalesEvents_RefundId",
                table: "AfterSalesEvents",
                column: "RefundId");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierReconciliations_ActorAccountId",
                table: "CarrierReconciliations",
                column: "ActorAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierReconciliations_BankReference",
                table: "CarrierReconciliations",
                column: "BankReference",
                unique: true,
                filter: "\"BankReference\" <> '' AND \"Status\" = 'CONFIRMED'");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierReconciliations_Reference",
                table: "CarrierReconciliations",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderComplaints_OrderId_Status",
                table: "OrderComplaints",
                columns: new[] { "OrderId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_OrderComplaints_RefundId",
                table: "OrderComplaints",
                column: "RefundId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderComplaints_UserId",
                table: "OrderComplaints",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformReceipts_ActorAccountId",
                table: "PlatformReceipts",
                column: "ActorAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformReceipts_PaymentId_ReceivedAt",
                table: "PlatformReceipts",
                columns: new[] { "PaymentId", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformReceipts_ReconciliationId",
                table: "PlatformReceipts",
                column: "ReconciliationId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformReceipts_Reference",
                table: "PlatformReceipts",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefundLines_OrderItemId",
                table: "RefundLines",
                column: "OrderItemId");

            migrationBuilder.CreateIndex(
                name: "IX_RefundLines_RefundId_OrderItemId",
                table: "RefundLines",
                columns: new[] { "RefundId", "OrderItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShippingCharges_Reference",
                table: "ShippingCharges",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShippingCharges_ShipmentId",
                table: "ShippingCharges",
                column: "ShipmentId");

            migrationBuilder.CreateIndex(
                name: "IX_ShippingCharges_StoreId",
                table: "ShippingCharges",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_ShopLedgerEntries_OrderId",
                table: "ShopLedgerEntries",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_ShopLedgerEntries_Reference",
                table: "ShopLedgerEntries",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShopLedgerEntries_StoreId_CreatedAt",
                table: "ShopLedgerEntries",
                columns: new[] { "StoreId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ShopWithdrawals_StoreId_IdempotencyKey",
                table: "ShopWithdrawals",
                columns: new[] { "StoreId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShopWithdrawals_TransferReference",
                table: "ShopWithdrawals",
                column: "TransferReference",
                unique: true,
                filter: "\"TransferReference\" <> ''");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AfterSalesEvents");

            migrationBuilder.DropTable(
                name: "MarketplaceFinanceConfigurations");

            migrationBuilder.DropTable(
                name: "PlatformReceipts");

            migrationBuilder.DropTable(
                name: "RefundLines");

            migrationBuilder.DropTable(
                name: "ShippingCharges");

            migrationBuilder.DropTable(
                name: "ShopLedgerEntries");

            migrationBuilder.DropTable(
                name: "ShopWithdrawals");

            migrationBuilder.DropTable(
                name: "OrderComplaints");

            migrationBuilder.DropTable(
                name: "CarrierReconciliations");

            migrationBuilder.DropIndex(
                name: "IX_Refunds_PaymentId",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "RefundedFee",
                table: "SellerSettlements");

            migrationBuilder.DropColumn(
                name: "RefundedGross",
                table: "SellerSettlements");

            migrationBuilder.DropColumn(
                name: "RefundedNet",
                table: "SellerSettlements");

            migrationBuilder.DropColumn(
                name: "SettledAt",
                table: "SellerSettlements");

            migrationBuilder.DropColumn(
                name: "EvidenceJson",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "FeeReversal",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "Mode",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ReturnCarrier",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ReturnReceivedAt",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ReturnStage",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ReturnTrackingCode",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ReversedPoints",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "SellerNetReversal",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ShopResponse",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ShopResponseDueAt",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "DeliveredAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ProtectionExpiresAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "SettledAt",
                table: "Orders");

            migrationBuilder.CreateIndex(
                name: "IX_Refunds_PaymentId",
                table: "Refunds",
                column: "PaymentId",
                unique: true,
                filter: "\"Status\" IN ('PENDING','APPROVED','COMPLETED')");
        }
    }
}
