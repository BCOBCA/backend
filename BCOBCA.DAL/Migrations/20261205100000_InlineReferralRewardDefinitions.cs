using BCOBCA.DAL.Context;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BCOBCA.DAL.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261205100000_InlineReferralRewardDefinitions")]
public sealed class InlineReferralRewardDefinitions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
        => migrationBuilder.AlterColumn<Guid>(name: "VoucherTemplateId", table: "ReferralRewardGrants", type: "uuid", nullable: true, oldClrType: typeof(Guid), oldType: "uuid");

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM \"ReferralRewardGrants\" WHERE \"VoucherTemplateId\" IS NULL) THEN RAISE EXCEPTION 'Cannot downgrade while inline referral rewards exist'; END IF; END $$;");
        migrationBuilder.AlterColumn<Guid>(name: "VoucherTemplateId", table: "ReferralRewardGrants", type: "uuid", nullable: false, oldClrType: typeof(Guid), oldType: "uuid", oldNullable: true);
    }
}
