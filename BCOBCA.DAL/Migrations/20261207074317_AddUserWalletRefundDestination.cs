using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class AddUserWalletRefundDestination : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Destination",
                table: "Refunds",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "ORIGINAL");

            migrationBuilder.CreateIndex(
                name: "IX_UserWalletTransactions_ReferenceType_ReferenceId_Type",
                table: "UserWalletTransactions",
                columns: new[] { "ReferenceType", "ReferenceId", "Type" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Refunds_Destination",
                table: "Refunds",
                sql: "\"Destination\" IN ('ORIGINAL', 'USER_WALLET')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_UserWalletTransactions_ReferenceType_ReferenceId_Type",
                table: "UserWalletTransactions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Refunds_Destination",
                table: "Refunds");

            migrationBuilder.DropColumn(
                name: "Destination",
                table: "Refunds");
        }
    }
}
