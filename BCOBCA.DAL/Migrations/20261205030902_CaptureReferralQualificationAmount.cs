using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class CaptureReferralQualificationAmount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "QualifiedOrderAmount",
                table: "AffiliateReferrals",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "AffiliateReferrals" WHERE "QualifiedOrderAmount" IS NOT NULL)
                    THEN RAISE EXCEPTION 'Cannot downgrade: immutable referral qualification evidence would be lost';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropColumn(
                name: "QualifiedOrderAmount",
                table: "AffiliateReferrals");
        }
    }
}
