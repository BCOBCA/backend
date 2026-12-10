using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddCarrierMonthlyClosings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CarrierMonthlyClosings",
                columns: table => new
                {
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    CodBalance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    FeeBalance = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ClosedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClosedByAccountId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarrierMonthlyClosings", x => x.Month);
                    table.CheckConstraint("CK_CarrierMonthlyClosing_Month", "EXTRACT(DAY FROM \"Month\") = 1");
                    table.ForeignKey(
                        name: "FK_CarrierMonthlyClosings_Accounts_ClosedByAccountId",
                        column: x => x.ClosedByAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierMonthlyClosings_ClosedByAccountId",
                table: "CarrierMonthlyClosings",
                column: "ClosedByAccountId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CarrierMonthlyClosings");
        }
    }
}
