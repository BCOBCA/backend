using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class ActualCashRounding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_MarketplaceTransfer_Proof",
                table: "MarketplaceTransfers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MarketplaceTransfer_Success",
                table: "MarketplaceTransfers");

            migrationBuilder.AddColumn<decimal>(
                name: "ActualCashAmount",
                table: "ShopWithdrawals",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RoundingDifference",
                table: "ShopWithdrawals",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ActualCashAmount",
                table: "Refunds",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RoundingDifference",
                table: "Refunds",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "BankAccountId",
                table: "MarketplaceTransfers",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<decimal>(
                name: "ActualCashAmount",
                table: "MarketplaceTransfers",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ExpectedCashAmount",
                table: "MarketplaceTransfers",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "RoundingDifference",
                table: "MarketplaceTransfers",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ShopWithdrawal_Cash",
                table: "ShopWithdrawals",
                sql: "(\"ActualCashAmount\" IS NULL AND \"RoundingDifference\" IS NULL) OR (\"ActualCashAmount\" IS NOT NULL AND \"RoundingDifference\" IS NOT NULL AND \"ActualCashAmount\" >= 0 AND trunc(\"ActualCashAmount\") = \"ActualCashAmount\" AND \"RoundingDifference\" = \"Amount\" - \"ActualCashAmount\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Refunds_Cash",
                table: "Refunds",
                sql: "(\"ActualCashAmount\" IS NULL AND \"RoundingDifference\" IS NULL) OR (\"ActualCashAmount\" IS NOT NULL AND \"RoundingDifference\" IS NOT NULL AND \"ActualCashAmount\" >= 0 AND trunc(\"ActualCashAmount\") = \"ActualCashAmount\" AND \"RoundingDifference\" = \"Amount\" - \"ActualCashAmount\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MarketplaceTransfer_ExpectedCash",
                table: "MarketplaceTransfers",
                sql: "\"ExpectedCashAmount\" >= 0 AND trunc(\"ExpectedCashAmount\") = \"ExpectedCashAmount\"");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MarketplaceTransfer_Proof",
                table: "MarketplaceTransfers",
                sql: "\"Status\" NOT IN ('VERIFIED_FAILED','SUCCEEDED') OR (\"CheckedAt\" IS NOT NULL AND \"CheckedByAccountId\" IS NOT NULL AND (\"ProofId\" IS NOT NULL OR (\"Status\" = 'SUCCEEDED' AND \"ActualCashAmount\" = 0)))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MarketplaceTransfer_Success",
                table: "MarketplaceTransfers",
                sql: "\"Status\" <> 'SUCCEEDED' OR (\"BankReference\" <> '' AND \"ExecutedAt\" IS NOT NULL AND \"ActualCashAmount\" IS NOT NULL AND \"RoundingDifference\" IS NOT NULL AND \"ActualCashAmount\" = \"ExpectedCashAmount\" AND \"RoundingDifference\" = \"Amount\" - \"ActualCashAmount\" AND (\"ActualCashAmount\" = 0 OR \"BankAccountId\" IS NOT NULL))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ShopWithdrawal_Cash",
                table: "ShopWithdrawals");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Refunds_Cash",
                table: "Refunds");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MarketplaceTransfer_ExpectedCash",
                table: "MarketplaceTransfers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MarketplaceTransfer_Proof",
                table: "MarketplaceTransfers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_MarketplaceTransfer_Success",
                table: "MarketplaceTransfers");

            migrationBuilder.DropColumn(
                name: "ActualCashAmount",
                table: "ShopWithdrawals");

            migrationBuilder.DropColumn(
                name: "RoundingDifference",
                table: "ShopWithdrawals");

            migrationBuilder.DropColumn(
                name: "ActualCashAmount",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "RoundingDifference",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "ActualCashAmount",
                table: "MarketplaceTransfers");

            migrationBuilder.DropColumn(
                name: "ExpectedCashAmount",
                table: "MarketplaceTransfers");

            migrationBuilder.DropColumn(
                name: "RoundingDifference",
                table: "MarketplaceTransfers");

            migrationBuilder.AlterColumn<Guid>(
                name: "BankAccountId",
                table: "MarketplaceTransfers",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_MarketplaceTransfer_Proof",
                table: "MarketplaceTransfers",
                sql: "\"Status\" NOT IN ('VERIFIED_FAILED','SUCCEEDED') OR (\"ProofId\" IS NOT NULL AND \"CheckedAt\" IS NOT NULL AND \"CheckedByAccountId\" IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_MarketplaceTransfer_Success",
                table: "MarketplaceTransfers",
                sql: "\"Status\" <> 'SUCCEEDED' OR (\"BankReference\" <> '' AND \"ExecutedAt\" IS NOT NULL)");
        }
    }
}
