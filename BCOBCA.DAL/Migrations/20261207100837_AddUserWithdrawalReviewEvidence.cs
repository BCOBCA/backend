using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddUserWithdrawalReviewEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ConfirmedAt",
                table: "AffiliateWithdrawals",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ConfirmedByAccountId",
                table: "AffiliateWithdrawals",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProcessedByAccountId",
                table: "AffiliateWithdrawals",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProofContentType",
                table: "AffiliateWithdrawals",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<byte[]>(
                name: "ProofImage",
                table: "AffiliateWithdrawals",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ProofUploadedAt",
                table: "AffiliateWithdrawals",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ProofUploadedByAccountId",
                table: "AffiliateWithdrawals",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "AffiliateWithdrawals",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ConfirmedAt",
                table: "AffiliateWithdrawals");

            migrationBuilder.DropColumn(
                name: "ConfirmedByAccountId",
                table: "AffiliateWithdrawals");

            migrationBuilder.DropColumn(
                name: "ProcessedByAccountId",
                table: "AffiliateWithdrawals");

            migrationBuilder.DropColumn(
                name: "ProofContentType",
                table: "AffiliateWithdrawals");

            migrationBuilder.DropColumn(
                name: "ProofImage",
                table: "AffiliateWithdrawals");

            migrationBuilder.DropColumn(
                name: "ProofUploadedAt",
                table: "AffiliateWithdrawals");

            migrationBuilder.DropColumn(
                name: "ProofUploadedByAccountId",
                table: "AffiliateWithdrawals");

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "AffiliateWithdrawals");
        }
    }
}
