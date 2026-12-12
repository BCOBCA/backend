using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformWallet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PlatformVoucherBudgets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    VoucherId = table.Column<Guid>(type: "uuid", nullable: false),
                    InitialAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    UnitAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Capacity = table.Column<int>(type: "integer", nullable: false),
                    HeldAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformVoucherBudgets", x => x.Id);
                    table.CheckConstraint("CK_PlatformVoucherBudget_Amount", "\"HeldAmount\" >= 0 AND \"InitialAmount\" > 0 AND \"Capacity\" > 0");
                    table.ForeignKey(
                        name: "FK_PlatformVoucherBudgets_Vouchers_VoucherId",
                        column: x => x.VoucherId,
                        principalTable: "Vouchers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlatformWalletEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Reference = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: true),
                    CashDelta = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    HeldDelta = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformWalletEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlatformWalletEntries_Accounts_ActorAccountId",
                        column: x => x.ActorAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlatformWalletRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    BankName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    AccountNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    AccountHolder = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    TransferReference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformWalletRequests", x => x.Id);
                    table.CheckConstraint("CK_PlatformWalletRequest_Amount", "\"Amount\" > 0 AND \"Amount\" = trunc(\"Amount\")");
                    table.ForeignKey(
                        name: "FK_PlatformWalletRequests_Accounts_ActorAccountId",
                        column: x => x.ActorAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlatformWallets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BankName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    AccountNumber = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    AccountHolder = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Revision = table.Column<Guid>(type: "uuid", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformWallets", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "PlatformWallets",
                columns: new[] { "Id", "AccountHolder", "AccountNumber", "BankName", "Revision", "UpdatedAt" },
                values: new object[] { new Guid("a4dd796f-96f0-45c5-bbbc-df7d7bf578a1"), "", "", "", new Guid("7c0ad693-ae80-4435-94bf-020a1830aa01"), new DateTimeOffset(new DateTime(1970, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformVoucherBudgets_VoucherId",
                table: "PlatformVoucherBudgets",
                column: "VoucherId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWalletEntries_ActorAccountId",
                table: "PlatformWalletEntries",
                column: "ActorAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWalletEntries_CreatedAt",
                table: "PlatformWalletEntries",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWalletEntries_Reference",
                table: "PlatformWalletEntries",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWalletRequests_ActorAccountId",
                table: "PlatformWalletRequests",
                column: "ActorAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWalletRequests_Status_CreatedAt",
                table: "PlatformWalletRequests",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWalletRequests_TransferReference",
                table: "PlatformWalletRequests",
                column: "TransferReference",
                unique: true,
                filter: "\"Status\" = 'CONFIRMED'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlatformVoucherBudgets");

            migrationBuilder.DropTable(
                name: "PlatformWalletEntries");

            migrationBuilder.DropTable(
                name: "PlatformWalletRequests");

            migrationBuilder.DropTable(
                name: "PlatformWallets");
        }
    }
}
