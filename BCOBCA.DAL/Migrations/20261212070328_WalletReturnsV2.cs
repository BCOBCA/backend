using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class WalletReturnsV2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReasonCode",
                table: "Refunds",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "OTHER");

            migrationBuilder.AddColumn<Guid>(
                name: "ReversalOfEntryId",
                table: "PlatformWalletEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InitiatorAccountId",
                table: "OrderComplaints",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InitiatorSide",
                table: "OrderComplaints",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "BUYER");

            migrationBuilder.AddColumn<string>(
                name: "EvidenceJson",
                table: "AfterSalesEvents",
                type: "text",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.CreateTable(
                name: "AfterSalesAttachments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UploaderAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Url = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    MediaType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    FileName = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AfterSalesAttachments", x => x.Id);
                    table.CheckConstraint("CK_AfterSalesAttachment_Size", "\"SizeBytes\" > 0 AND \"SizeBytes\" <= 26214400");
                    table.ForeignKey(
                        name: "FK_AfterSalesAttachments_Accounts_UploaderAccountId",
                        column: x => x.UploaderAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlatformWalletCashReceipts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    SourceReference = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    BankReference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformWalletCashReceipts", x => x.Id);
                    table.CheckConstraint("CK_PlatformWalletCashReceipt_Amount", "\"Amount\" > 0 AND \"Amount\" = trunc(\"Amount\")");
                    table.ForeignKey(
                        name: "FK_PlatformWalletCashReceipts_Accounts_ActorAccountId",
                        column: x => x.ActorAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlatformWalletReserves",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    HeldAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    IsFunded = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformWalletReserves", x => x.Id);
                    table.CheckConstraint("CK_PlatformWalletReserve_Amount", "\"HeldAmount\" >= 0");
                });

            migrationBuilder.CreateTable(
                name: "ReturnShipments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RefundId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedByAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    ClientReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Carrier = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    GhnShopId = table.Column<int>(type: "integer", nullable: false),
                    RequestJson = table.Column<string>(type: "text", nullable: false),
                    TrackingCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    CreationAttempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ProviderUpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DeliveredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FailureReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReturnShipments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReturnShipments_Accounts_RequestedByAccountId",
                        column: x => x.RequestedByAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReturnShipments_Refunds_RefundId",
                        column: x => x.RefundId,
                        principalTable: "Refunds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReturnShipments_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWalletEntries_ReversalOfEntryId",
                table: "PlatformWalletEntries",
                column: "ReversalOfEntryId",
                unique: true,
                filter: "\"ReversalOfEntryId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OrderComplaints_InitiatorAccountId",
                table: "OrderComplaints",
                column: "InitiatorAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSalesAttachments_UploaderAccountId",
                table: "AfterSalesAttachments",
                column: "UploaderAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_AfterSalesAttachments_Url",
                table: "AfterSalesAttachments",
                column: "Url",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWalletCashReceipts_ActorAccountId",
                table: "PlatformWalletCashReceipts",
                column: "ActorAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWalletCashReceipts_BankReference",
                table: "PlatformWalletCashReceipts",
                column: "BankReference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWalletCashReceipts_Kind_SourceReference",
                table: "PlatformWalletCashReceipts",
                columns: new[] { "Kind", "SourceReference" });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWalletReserves_Kind_SourceId",
                table: "PlatformWalletReserves",
                columns: new[] { "Kind", "SourceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReturnShipments_ClientReference",
                table: "ReturnShipments",
                column: "ClientReference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReturnShipments_RefundId",
                table: "ReturnShipments",
                column: "RefundId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReturnShipments_RequestedByAccountId",
                table: "ReturnShipments",
                column: "RequestedByAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnShipments_Status_NextAttemptAt",
                table: "ReturnShipments",
                columns: new[] { "Status", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ReturnShipments_StoreId",
                table: "ReturnShipments",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_ReturnShipments_TrackingCode",
                table: "ReturnShipments",
                column: "TrackingCode",
                unique: true,
                filter: "\"TrackingCode\" <> ''");

            migrationBuilder.AddForeignKey(
                name: "FK_OrderComplaints_Accounts_InitiatorAccountId",
                table: "OrderComplaints",
                column: "InitiatorAccountId",
                principalTable: "Accounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PlatformWalletEntries_PlatformWalletEntries_ReversalOfEntry~",
                table: "PlatformWalletEntries",
                column: "ReversalOfEntryId",
                principalTable: "PlatformWalletEntries",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OrderComplaints_Accounts_InitiatorAccountId",
                table: "OrderComplaints");

            migrationBuilder.DropForeignKey(
                name: "FK_PlatformWalletEntries_PlatformWalletEntries_ReversalOfEntry~",
                table: "PlatformWalletEntries");

            migrationBuilder.DropTable(
                name: "AfterSalesAttachments");

            migrationBuilder.DropTable(
                name: "PlatformWalletCashReceipts");

            migrationBuilder.DropTable(
                name: "PlatformWalletReserves");

            migrationBuilder.DropTable(
                name: "ReturnShipments");

            migrationBuilder.DropIndex(
                name: "IX_PlatformWalletEntries_ReversalOfEntryId",
                table: "PlatformWalletEntries");

            migrationBuilder.DropIndex(
                name: "IX_OrderComplaints_InitiatorAccountId",
                table: "OrderComplaints");

            migrationBuilder.DropColumn(
                name: "ReasonCode",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ReversalOfEntryId",
                table: "PlatformWalletEntries");

            migrationBuilder.DropColumn(
                name: "InitiatorAccountId",
                table: "OrderComplaints");

            migrationBuilder.DropColumn(
                name: "InitiatorSide",
                table: "OrderComplaints");

            migrationBuilder.DropColumn(
                name: "EvidenceJson",
                table: "AfterSalesEvents");
        }
    }
}
