using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class VersionReferralPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PolicyId",
                table: "ReferralPeriods",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PolicyVersion",
                table: "ReferralPeriods",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegistrationDeviceId",
                table: "AffiliateReferrals",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegistrationIpAddress",
                table: "AffiliateReferrals",
                type: "character varying(45)",
                maxLength: 45,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegistrationOs",
                table: "AffiliateReferrals",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegistrationPlatform",
                table: "AffiliateReferrals",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ReferralPolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PeriodType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    ConfigurationJson = table.Column<string>(type: "jsonb", nullable: false),
                    VoucherSnapshotsJson = table.Column<string>(type: "jsonb", nullable: false),
                    Announcement = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActivatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReferralPolicies", x => x.Id);
                    table.CheckConstraint("CK_ReferralPolicies_Type", "\"PeriodType\" IN ('MONTHLY_TOP', 'ANNUAL_RANK')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReferralPeriods_PolicyId",
                table: "ReferralPeriods",
                column: "PolicyId");

            migrationBuilder.CreateIndex(
                name: "IX_ReferralPolicies_PeriodType",
                table: "ReferralPolicies",
                column: "PeriodType",
                unique: true,
                filter: "\"Status\" = 'ACTIVE'");

            migrationBuilder.CreateIndex(
                name: "IX_ReferralPolicies_PeriodType_EffectiveFrom",
                table: "ReferralPolicies",
                columns: new[] { "PeriodType", "EffectiveFrom" },
                unique: true,
                filter: "\"Status\" IN ('SCHEDULED', 'ACTIVE', 'REPLACED')");

            migrationBuilder.CreateIndex(
                name: "IX_ReferralPolicies_PeriodType_Version",
                table: "ReferralPolicies",
                columns: new[] { "PeriodType", "Version" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ReferralPeriods_ReferralPolicies_PolicyId",
                table: "ReferralPeriods",
                column: "PolicyId",
                principalTable: "ReferralPolicies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "ReferralPolicies")
                        OR EXISTS (SELECT 1 FROM "AffiliateReferrals" WHERE "RegistrationDeviceId" IS NOT NULL OR "RegistrationIpAddress" IS NOT NULL OR "RegistrationPlatform" IS NOT NULL OR "RegistrationOs" IS NOT NULL)
                    THEN RAISE EXCEPTION 'Cannot downgrade: referral policies or registration evidence would be lost';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_ReferralPeriods_ReferralPolicies_PolicyId",
                table: "ReferralPeriods");

            migrationBuilder.DropTable(
                name: "ReferralPolicies");

            migrationBuilder.DropIndex(
                name: "IX_ReferralPeriods_PolicyId",
                table: "ReferralPeriods");

            migrationBuilder.DropColumn(
                name: "PolicyId",
                table: "ReferralPeriods");

            migrationBuilder.DropColumn(
                name: "PolicyVersion",
                table: "ReferralPeriods");

            migrationBuilder.DropColumn(
                name: "RegistrationDeviceId",
                table: "AffiliateReferrals");

            migrationBuilder.DropColumn(
                name: "RegistrationIpAddress",
                table: "AffiliateReferrals");

            migrationBuilder.DropColumn(
                name: "RegistrationOs",
                table: "AffiliateReferrals");

            migrationBuilder.DropColumn(
                name: "RegistrationPlatform",
                table: "AffiliateReferrals");
        }
    }
}
