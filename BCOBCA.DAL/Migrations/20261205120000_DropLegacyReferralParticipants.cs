using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class DropLegacyReferralParticipants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Hold the lock through DROP so a concurrent old client cannot enroll after the check.
            migrationBuilder.Sql("""
                LOCK TABLE "ReferralParticipants" IN ACCESS EXCLUSIVE MODE;
                DO $guard$
                BEGIN
                    IF EXISTS (SELECT 1 FROM "ReferralParticipants") THEN
                        RAISE EXCEPTION 'Cannot remove ReferralParticipants: unexpected enrollment data exists; review or migrate it explicitly first.';
                    END IF;
                END
                $guard$;
                """);
            migrationBuilder.DropTable(
                name: "ReferralParticipants");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReferralParticipants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    JoinedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReferralParticipants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReferralParticipants_ReferralPeriods_PeriodId",
                        column: x => x.PeriodId,
                        principalTable: "ReferralPeriods",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReferralParticipants_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReferralParticipants_PeriodId_UserId",
                table: "ReferralParticipants",
                columns: new[] { "PeriodId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReferralParticipants_UserId",
                table: "ReferralParticipants",
                column: "UserId");
        }
    }
}
