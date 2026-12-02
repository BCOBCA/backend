using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class VoucherOnlyShippingSupport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<bool>(
                name: "SponsorStandardShipping",
                table: "MarketplaceFinanceConfigurations",
                type: "boolean",
                nullable: false,
                defaultValue: false,
                oldClrType: typeof(bool),
                oldType: "boolean",
                oldDefaultValue: true);

            migrationBuilder.UpdateData(
                table: "MarketplaceFinanceConfigurations",
                keyColumn: "Id",
                keyValue: new Guid("d3116674-d1e5-4497-9ae0-e788203c4621"),
                column: "SponsorStandardShipping",
                value: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<bool>(
                name: "SponsorStandardShipping",
                table: "MarketplaceFinanceConfigurations",
                type: "boolean",
                nullable: false,
                defaultValue: true,
                oldClrType: typeof(bool),
                oldType: "boolean",
                oldDefaultValue: false);

            migrationBuilder.UpdateData(
                table: "MarketplaceFinanceConfigurations",
                keyColumn: "Id",
                keyValue: new Guid("d3116674-d1e5-4497-9ae0-e788203c4621"),
                column: "SponsorStandardShipping",
                value: true);
        }
    }
}
