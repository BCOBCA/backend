using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class CarrierCompensationEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CarrierCompensations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ShipmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ClaimedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ApprovedAmount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Reason = table.Column<string>(type: "text", nullable: false),
                    Resolution = table.Column<string>(type: "text", nullable: false),
                    BankReference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActorAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CarrierCompensations", x => x.Id);
                    table.CheckConstraint("CK_CarrierCompensation_Amounts", "\"ClaimedAmount\" > 0 AND (\"ApprovedAmount\" IS NULL OR (\"ApprovedAmount\" >= 0 AND \"ApprovedAmount\" <= \"ClaimedAmount\"))");
                    table.ForeignKey(
                        name: "FK_CarrierCompensations_Accounts_ActorAccountId",
                        column: x => x.ActorAccountId,
                        principalTable: "Accounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CarrierCompensations_Shipments_ShipmentId",
                        column: x => x.ShipmentId,
                        principalTable: "Shipments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCompensations_ActorAccountId",
                table: "CarrierCompensations",
                column: "ActorAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCompensations_BankReference",
                table: "CarrierCompensations",
                column: "BankReference",
                unique: true,
                filter: "\"BankReference\" <> ''");

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCompensations_Reference",
                table: "CarrierCompensations",
                column: "Reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CarrierCompensations_ShipmentId",
                table: "CarrierCompensations",
                column: "ShipmentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CarrierCompensations");
        }
    }
}
