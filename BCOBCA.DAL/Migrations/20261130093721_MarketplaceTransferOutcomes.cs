using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class MarketplaceTransferOutcomes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MarketplaceTransfers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectType = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: true),
                    BankAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    BankName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    MaskedAccountNumber = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    BankSnapshotEncrypted = table.Column<string>(type: "text", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    BankReference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ExecutedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    PreparedByAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckedByAccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProofId = table.Column<Guid>(type: "uuid", nullable: true),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OutcomeHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarketplaceTransfers", x => x.Id);
                    table.CheckConstraint("CK_MarketplaceTransfer_Amount", "\"Amount\" > 0");
                    table.CheckConstraint("CK_MarketplaceTransfer_Proof", "\"Status\" NOT IN ('VERIFIED_FAILED','SUCCEEDED') OR (\"ProofId\" IS NOT NULL AND \"CheckedAt\" IS NOT NULL AND \"CheckedByAccountId\" IS NOT NULL)");
                    table.CheckConstraint("CK_MarketplaceTransfer_Status", "\"Status\" IN ('PROCESSING','UNKNOWN','VERIFIED_FAILED','SUCCEEDED')");
                    table.CheckConstraint("CK_MarketplaceTransfer_Subject", "\"SubjectType\" IN ('WITHDRAWAL','REFUND')");
                    table.CheckConstraint("CK_MarketplaceTransfer_Success", "\"Status\" <> 'SUCCEEDED' OR (\"BankReference\" <> '' AND \"ExecutedAt\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_MarketplaceTransfers_Accounts_CheckedByAccountId",
                        column: x => x.CheckedByAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarketplaceTransfers_Accounts_OwnerAccountId",
                        column: x => x.OwnerAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarketplaceTransfers_Accounts_PreparedByAccountId",
                        column: x => x.PreparedByAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarketplaceTransfers_MarketplaceBankAccounts_BankAccountId",
                        column: x => x.BankAccountId,
                        principalTable: "MarketplaceBankAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarketplaceTransfers_MarketplaceFinancialProofs_ProofId",
                        column: x => x.ProofId,
                        principalTable: "MarketplaceFinancialProofs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarketplaceTransfers_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceTransfers_BankAccountId",
                table: "MarketplaceTransfers",
                column: "BankAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceTransfers_BankReference",
                table: "MarketplaceTransfers",
                column: "BankReference",
                unique: true,
                filter: "\"Status\" = 'SUCCEEDED' AND \"BankReference\" <> ''");

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceTransfers_CheckedByAccountId",
                table: "MarketplaceTransfers",
                column: "CheckedByAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceTransfers_OwnerAccountId",
                table: "MarketplaceTransfers",
                column: "OwnerAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceTransfers_PreparedByAccountId",
                table: "MarketplaceTransfers",
                column: "PreparedByAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceTransfers_ProofId",
                table: "MarketplaceTransfers",
                column: "ProofId");

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceTransfers_StoreId",
                table: "MarketplaceTransfers",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceTransfers_SubjectType_SubjectId",
                table: "MarketplaceTransfers",
                columns: new[] { "SubjectType", "SubjectId" },
                unique: true,
                filter: "\"Status\" IN ('PROCESSING','UNKNOWN','SUCCEEDED')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MarketplaceTransfers");
        }
    }
}
