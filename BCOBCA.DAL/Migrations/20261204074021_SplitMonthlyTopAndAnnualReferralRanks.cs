using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class SplitMonthlyTopAndAnnualReferralRanks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ReferralPeriods_Month",
                table: "ReferralPeriods");

            migrationBuilder.AddColumn<Guid>(
                name: "ParentAnnualId",
                table: "ReferralPeriods",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PeriodType",
                table: "ReferralPeriods",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "LEGACY_MONTHLY");

            migrationBuilder.CreateIndex(
                name: "IX_ReferralPeriods_ParentAnnualId",
                table: "ReferralPeriods",
                column: "ParentAnnualId");

            migrationBuilder.CreateIndex(
                name: "IX_ReferralPeriods_PeriodType_Month",
                table: "ReferralPeriods",
                columns: new[] { "PeriodType", "Month" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ReferralPeriods_ReferralPeriods_ParentAnnualId",
                table: "ReferralPeriods",
                column: "ParentAnnualId",
                principalTable: "ReferralPeriods",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "ReferralPeriods" WHERE "PeriodType" <> 'LEGACY_MONTHLY' OR "ParentAnnualId" IS NOT NULL) THEN
                        RAISE EXCEPTION 'Cannot downgrade while monthly Top or annual rank periods exist. Preserve and reconcile these periods before any downgrade.';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_ReferralPeriods_ReferralPeriods_ParentAnnualId",
                table: "ReferralPeriods");

            migrationBuilder.DropIndex(
                name: "IX_ReferralPeriods_ParentAnnualId",
                table: "ReferralPeriods");

            migrationBuilder.DropIndex(
                name: "IX_ReferralPeriods_PeriodType_Month",
                table: "ReferralPeriods");

            migrationBuilder.DropColumn(
                name: "ParentAnnualId",
                table: "ReferralPeriods");

            migrationBuilder.DropColumn(
                name: "PeriodType",
                table: "ReferralPeriods");

            migrationBuilder.CreateIndex(
                name: "IX_ReferralPeriods_Month",
                table: "ReferralPeriods",
                column: "Month",
                unique: true);
        }
    }
}
