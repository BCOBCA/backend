using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class IndexUserRegistrationEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Users_RegistrationDeviceId",
                table: "Users",
                column: "RegistrationDeviceId",
                filter: "\"RegistrationDeviceId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Users_RegistrationIpAddress",
                table: "Users",
                column: "RegistrationIpAddress",
                filter: "\"RegistrationIpAddress\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Users_RegistrationDeviceId",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_RegistrationIpAddress",
                table: "Users");
        }
    }
}
