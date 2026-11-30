using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class PlatformVoucherFunding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Refunds_Amount",
                table: "Refunds");

            migrationBuilder.AddColumn<decimal>(
                name: "PlatformVoucherSubsidy",
                table: "SettlementRefundAllocations",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PlatformVoucherSubsidy",
                table: "SellerSettlements",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PlatformVoucherSubsidy",
                table: "SellerOrders",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PlatformVoucherSubsidy",
                table: "RefundLines",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PlatformVoucherSubsidy",
                table: "OrderItems",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Refunds_Amount",
                table: "Refunds",
                sql: "\"Amount\" >= 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Refunds_Amount",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "PlatformVoucherSubsidy",
                table: "SettlementRefundAllocations");

            migrationBuilder.DropColumn(
                name: "PlatformVoucherSubsidy",
                table: "SellerSettlements");

            migrationBuilder.DropColumn(
                name: "PlatformVoucherSubsidy",
                table: "SellerOrders");

            migrationBuilder.DropColumn(
                name: "PlatformVoucherSubsidy",
                table: "RefundLines");

            migrationBuilder.DropColumn(
                name: "PlatformVoucherSubsidy",
                table: "OrderItems");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Refunds_Amount",
                table: "Refunds",
                sql: "\"Amount\" > 0");
        }
    }
}
