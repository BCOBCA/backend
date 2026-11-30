using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class MarketplaceBankVerification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MarketplaceFinancialProofs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SubjectType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    SubjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    UploadedByAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Content = table.Column<byte[]>(type: "bytea", nullable: false),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarketplaceFinancialProofs", x => x.Id);
                    table.CheckConstraint("CK_MarketplaceFinancialProof_Size", "octet_length(\"Content\") BETWEEN 12 AND 5242880");
                    table.CheckConstraint("CK_MarketplaceFinancialProof_Type", "\"ContentType\" IN ('image/png','image/jpeg','image/webp')");
                    table.ForeignKey(
                        name: "FK_MarketplaceFinancialProofs_Accounts_OwnerAccountId",
                        column: x => x.OwnerAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarketplaceFinancialProofs_Accounts_UploadedByAccountId",
                        column: x => x.UploadedByAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MarketplaceBankAccounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    StoreId = table.Column<Guid>(type: "uuid", nullable: true),
                    Purpose = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    BankName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    MaskedAccountNumber = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    DetailsEncrypted = table.Column<string>(type: "text", nullable: false),
                    RequestHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ReviewReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ReviewHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    VerificationProofId = table.Column<Guid>(type: "uuid", nullable: true),
                    VerifiedByAccountId = table.Column<Guid>(type: "uuid", nullable: true),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MarketplaceBankAccounts", x => x.Id);
                    table.CheckConstraint("CK_MarketplaceBankAccount_Purpose", "(\"Purpose\" = 'SHOP_WITHDRAWAL' AND \"StoreId\" IS NOT NULL) OR (\"Purpose\" = 'CUSTOMER_REFUND' AND \"StoreId\" IS NULL)");
                    table.CheckConstraint("CK_MarketplaceBankAccount_Status", "\"Status\" IN ('PENDING','VERIFIED','REJECTED','REVOKED')");
                    table.CheckConstraint("CK_MarketplaceBankAccount_Verified", "\"Status\" <> 'VERIFIED' OR (\"VerifiedAt\" IS NOT NULL AND \"VerifiedByAccountId\" IS NOT NULL AND \"VerificationProofId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_MarketplaceBankAccounts_Accounts_OwnerAccountId",
                        column: x => x.OwnerAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarketplaceBankAccounts_Accounts_VerifiedByAccountId",
                        column: x => x.VerifiedByAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarketplaceBankAccounts_MarketplaceFinancialProofs_Verifica~",
                        column: x => x.VerificationProofId,
                        principalTable: "MarketplaceFinancialProofs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MarketplaceBankAccounts_Stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "Stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceBankAccounts_OwnerAccountId_Status_Purpose",
                table: "MarketplaceBankAccounts",
                columns: new[] { "OwnerAccountId", "Status", "Purpose" });

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceBankAccounts_StoreId",
                table: "MarketplaceBankAccounts",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceBankAccounts_VerificationProofId",
                table: "MarketplaceBankAccounts",
                column: "VerificationProofId");

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceBankAccounts_VerifiedByAccountId",
                table: "MarketplaceBankAccounts",
                column: "VerifiedByAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceFinancialProofs_OwnerAccountId",
                table: "MarketplaceFinancialProofs",
                column: "OwnerAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceFinancialProofs_SubjectType_SubjectId",
                table: "MarketplaceFinancialProofs",
                columns: new[] { "SubjectType", "SubjectId" });

            migrationBuilder.CreateIndex(
                name: "IX_MarketplaceFinancialProofs_UploadedByAccountId",
                table: "MarketplaceFinancialProofs",
                column: "UploadedByAccountId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MarketplaceBankAccounts");

            migrationBuilder.DropTable(
                name: "MarketplaceFinancialProofs");
        }
    }
}
