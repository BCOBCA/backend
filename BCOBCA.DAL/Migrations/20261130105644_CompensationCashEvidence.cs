using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class CompensationCashEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "ReceivedCashAmount",
                table: "CarrierCompensations",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RoundingDifference",
                table: "CarrierCompensations",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CarrierCompensation_Cash",
                table: "CarrierCompensations",
                sql: "(\"ReceivedCashAmount\" IS NULL AND \"RoundingDifference\" IS NULL) OR (\"ReceivedCashAmount\" >= 0 AND trunc(\"ReceivedCashAmount\") = \"ReceivedCashAmount\" AND \"ReceivedCashAmount\" - \"ApprovedAmount\" = \"RoundingDifference\")");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CarrierCompensation_Cash",
                table: "CarrierCompensations");

            migrationBuilder.DropColumn(
                name: "ReceivedCashAmount",
                table: "CarrierCompensations");

            migrationBuilder.DropColumn(
                name: "RoundingDifference",
                table: "CarrierCompensations");
        }
    }
}
