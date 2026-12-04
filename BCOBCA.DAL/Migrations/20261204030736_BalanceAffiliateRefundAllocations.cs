using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class BalanceAffiliateRefundAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SettlementRefundAllocation_Amounts",
                table: "SettlementRefundAllocations");

            migrationBuilder.AddColumn<decimal>(
                name: "ShopAffiliateAmount",
                table: "SettlementRefundAllocations",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddCheckConstraint(
                name: "CK_SettlementRefundAllocation_Amounts",
                table: "SettlementRefundAllocations",
                sql: "\"GrossAmount\" >= 0 AND \"FeeAmount\" >= 0 AND \"NetAmount\" >= 0 AND \"ShopAffiliateAmount\" >= 0 AND \"GrossAmount\" = \"FeeAmount\" + \"NetAmount\" + \"ShopAffiliateAmount\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SettlementRefundAllocation_Amounts",
                table: "SettlementRefundAllocations");

            migrationBuilder.DropColumn(
                name: "ShopAffiliateAmount",
                table: "SettlementRefundAllocations");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SettlementRefundAllocation_Amounts",
                table: "SettlementRefundAllocations",
                sql: "\"GrossAmount\" >= 0 AND \"FeeAmount\" >= 0 AND \"NetAmount\" >= 0 AND \"GrossAmount\" = \"FeeAmount\" + \"NetAmount\"");
        }
    }
}
