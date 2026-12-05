using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class RequireReferralAwardApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ApprovedAt",
                table: "ReferralRewardGrants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ApprovedByAccountId",
                table: "ReferralRewardGrants",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReferralRewardGrants_ApprovedByAccountId",
                table: "ReferralRewardGrants",
                column: "ApprovedByAccountId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ReferralRewardGrants_Approval",
                table: "ReferralRewardGrants",
                sql: "(\"ApprovedByAccountId\" IS NULL) = (\"ApprovedAt\" IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_ReferralRewardGrants_Accounts_ApprovedByAccountId",
                table: "ReferralRewardGrants",
                column: "ApprovedByAccountId",
                principalTable: "Accounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql("UPDATE \"ReferralRewardGrants\" SET \"Status\" = 'AWAITING_APPROVAL' WHERE \"Status\" = 'PENDING' AND \"ApprovedAt\" IS NULL AND \"ApprovedByAccountId\" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN IF EXISTS (SELECT 1 FROM "ReferralRewardGrants" WHERE "ApprovedAt" IS NOT NULL OR "ApprovedByAccountId" IS NOT NULL)
                THEN RAISE EXCEPTION 'Cannot downgrade: referral award approval audit evidence would be lost'; END IF; END $$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_ReferralRewardGrants_Accounts_ApprovedByAccountId",
                table: "ReferralRewardGrants");

            migrationBuilder.DropIndex(
                name: "IX_ReferralRewardGrants_ApprovedByAccountId",
                table: "ReferralRewardGrants");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ReferralRewardGrants_Approval",
                table: "ReferralRewardGrants");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "ReferralRewardGrants");

            migrationBuilder.DropColumn(
                name: "ApprovedByAccountId",
                table: "ReferralRewardGrants");
        }
    }
}
