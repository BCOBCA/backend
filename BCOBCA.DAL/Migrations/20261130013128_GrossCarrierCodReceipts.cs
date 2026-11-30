using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class GrossCarrierCodReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CodAccountHolder",
                table: "MarketplaceFinanceConfigurations",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "CodAccountNumber",
                table: "MarketplaceFinanceConfigurations",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "CodBankBin",
                table: "MarketplaceFinanceConfigurations",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "CodBankName",
                table: "MarketplaceFinanceConfigurations",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "CarrierCodCollections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShipmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CollectedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarrierCodCollections", x => x.Id);
                    table.CheckConstraint("CK_CarrierCodCollection", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_CarrierCodCollections_Shipments_ShipmentId",
                        column: x => x.ShipmentId,
                        principalTable: "Shipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CarrierCodTransfers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestHash = table.Column<string>(type: "text", nullable: false),
                    Code = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: false),
                    From = table.Column<DateOnly>(type: "date", nullable: false),
                    To = table.Column<DateOnly>(type: "date", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    BankBin = table.Column<string>(type: "text", nullable: false),
                    BankName = table.Column<string>(type: "text", nullable: false),
                    AccountNumber = table.Column<string>(type: "text", nullable: false),
                    AccountHolder = table.Column<string>(type: "text", nullable: false),
                    QrPayload = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Note = table.Column<string>(type: "text", nullable: false),
                    BankReference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarrierCodTransfers", x => x.Id);
                    table.CheckConstraint("CK_CarrierCodTransfer", "\"Amount\" > 0 AND \"From\" <= \"To\" AND \"Status\" IN ('PENDING','CONFIRMED','CANCELLED')");
                    table.ForeignKey(
                        name: "FK_CarrierCodTransfers_Accounts_CreatedBy",
                        column: x => x.CreatedBy,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CarrierCodEvidence",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TransferId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileName = table.Column<string>(type: "text", nullable: false),
                    ContentType = table.Column<string>(type: "text", nullable: false),
                    Content = table.Column<byte[]>(type: "bytea", nullable: false),
                    Sha256 = table.Column<string>(type: "text", nullable: false),
                    UploadedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarrierCodEvidence", x => x.Id);
                    table.CheckConstraint("CK_CarrierCodEvidence_Size", "octet_length(\"Content\") BETWEEN 1 AND 5242880");
                    table.ForeignKey(
                        name: "FK_CarrierCodEvidence_Accounts_UploadedBy",
                        column: x => x.UploadedBy,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierCodEvidence_CarrierCodTransfers_TransferId",
                        column: x => x.TransferId,
                        principalTable: "CarrierCodTransfers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CarrierCodLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TransferId = table.Column<Guid>(type: "uuid", nullable: false),
                    ShipmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarrierCodLines", x => x.Id);
                    table.CheckConstraint("CK_CarrierCodLine", "\"Amount\" > 0");
                    table.ForeignKey(
                        name: "FK_CarrierCodLines_CarrierCodTransfers_TransferId",
                        column: x => x.TransferId,
                        principalTable: "CarrierCodTransfers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierCodLines_Shipments_ShipmentId",
                        column: x => x.ShipmentId,
                        principalTable: "Shipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CarrierCodEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TransferId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "text", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    EvidenceId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarrierCodEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CarrierCodEvents_Accounts_ActorAccountId",
                        column: x => x.ActorAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierCodEvents_CarrierCodEvidence_EvidenceId",
                        column: x => x.EvidenceId,
                        principalTable: "CarrierCodEvidence",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierCodEvents_CarrierCodTransfers_TransferId",
                        column: x => x.TransferId,
                        principalTable: "CarrierCodTransfers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.UpdateData(
                table: "MarketplaceFinanceConfigurations",
                keyColumn: "Id",
                keyValue: new Guid("d3116674-d1e5-4497-9ae0-e788203c4621"),
                columns: new[] { "CodAccountHolder", "CodAccountNumber", "CodBankBin", "CodBankName" },
                values: new object[] { "", "", "", "" });

            // Preserve the known collected amount for legacy shipments. The historical
            // fallback date is the best stored evidence, never a fabricated bank receipt.
            migrationBuilder.Sql("""
                INSERT INTO "CarrierCodCollections" ("Id", "ShipmentId", "Amount", "CollectedAt")
                SELECT gen_random_uuid(), s."Id", s."CollectedCodAmount",
                    COALESCE(s."DeliveredAt", p."PaidAt", p."CreatedAt")
                FROM "Shipments" s JOIN "Payments" p ON p."OrderId" = s."OrderId"
                WHERE s."Carrier" = 'GHN' AND p."PaymentMethod" = 'COD' AND s."CollectedCodAmount" > 0;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCodCollections_ShipmentId_CollectedAt",
                table: "CarrierCodCollections",
                columns: new[] { "ShipmentId", "CollectedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCodEvents_ActorAccountId",
                table: "CarrierCodEvents",
                column: "ActorAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCodEvents_EvidenceId",
                table: "CarrierCodEvents",
                column: "EvidenceId");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCodEvents_TransferId_CreatedAt",
                table: "CarrierCodEvents",
                columns: new[] { "TransferId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCodEvidence_TransferId_Sha256",
                table: "CarrierCodEvidence",
                columns: new[] { "TransferId", "Sha256" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCodEvidence_UploadedBy",
                table: "CarrierCodEvidence",
                column: "UploadedBy");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCodLines_ShipmentId",
                table: "CarrierCodLines",
                column: "ShipmentId");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCodLines_TransferId_ShipmentId",
                table: "CarrierCodLines",
                columns: new[] { "TransferId", "ShipmentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCodTransfers_BankReference",
                table: "CarrierCodTransfers",
                column: "BankReference",
                unique: true,
                filter: "\"BankReference\" <> ''");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCodTransfers_Code",
                table: "CarrierCodTransfers",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCodTransfers_CreatedAt",
                table: "CarrierCodTransfers",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCodTransfers_CreatedBy",
                table: "CarrierCodTransfers",
                column: "CreatedBy");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CarrierCodCollections");

            migrationBuilder.DropTable(
                name: "CarrierCodEvents");

            migrationBuilder.DropTable(
                name: "CarrierCodLines");

            migrationBuilder.DropTable(
                name: "CarrierCodEvidence");

            migrationBuilder.DropTable(
                name: "CarrierCodTransfers");

            migrationBuilder.DropColumn(
                name: "CodAccountHolder",
                table: "MarketplaceFinanceConfigurations");

            migrationBuilder.DropColumn(
                name: "CodAccountNumber",
                table: "MarketplaceFinanceConfigurations");

            migrationBuilder.DropColumn(
                name: "CodBankBin",
                table: "MarketplaceFinanceConfigurations");

            migrationBuilder.DropColumn(
                name: "CodBankName",
                table: "MarketplaceFinanceConfigurations");
        }
    }
}
