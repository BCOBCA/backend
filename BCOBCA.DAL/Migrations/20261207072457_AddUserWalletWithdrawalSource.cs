using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddUserWalletWithdrawalSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "WalletId",
                table: "AffiliateWithdrawals",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "UserWalletId",
                table: "AffiliateWithdrawals",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AffiliateWithdrawals_UserWalletId_IdempotencyKey",
                table: "AffiliateWithdrawals",
                columns: new[] { "UserWalletId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_AffiliateWithdrawals_WalletSource",
                table: "AffiliateWithdrawals",
                sql: "(\"WalletId\" IS NOT NULL AND \"UserWalletId\" IS NULL) OR (\"WalletId\" IS NULL AND \"UserWalletId\" IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_AffiliateWithdrawals_UserWallets_UserWalletId",
                table: "AffiliateWithdrawals",
                column: "UserWalletId",
                principalTable: "UserWallets",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AffiliateWithdrawals_UserWallets_UserWalletId",
                table: "AffiliateWithdrawals");

            migrationBuilder.DropIndex(
                name: "IX_AffiliateWithdrawals_UserWalletId_IdempotencyKey",
                table: "AffiliateWithdrawals");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AffiliateWithdrawals_WalletSource",
                table: "AffiliateWithdrawals");

            migrationBuilder.DropColumn(
                name: "UserWalletId",
                table: "AffiliateWithdrawals");

            migrationBuilder.AlterColumn<Guid>(
                name: "WalletId",
                table: "AffiliateWithdrawals",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
