using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BCOBCA.DAL.Migrations
{
    /// <inheritdoc />
    public partial class CaptureUserRegistrationEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RegistrationDeviceId",
                table: "Users",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegistrationIpAddress",
                table: "Users",
                type: "character varying(45)",
                maxLength: 45,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegistrationOs",
                table: "Users",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RegistrationPlatform",
                table: "Users",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "Users" WHERE "RegistrationDeviceId" IS NOT NULL OR "RegistrationIpAddress" IS NOT NULL OR "RegistrationPlatform" IS NOT NULL OR "RegistrationOs" IS NOT NULL)
                    THEN RAISE EXCEPTION 'Cannot downgrade: original user registration evidence would be lost';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropColumn(
                name: "RegistrationDeviceId",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "RegistrationIpAddress",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "RegistrationOs",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "RegistrationPlatform",
                table: "Users");
        }
    }
}
