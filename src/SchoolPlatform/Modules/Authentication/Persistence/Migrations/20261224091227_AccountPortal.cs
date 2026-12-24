using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolPlatform.Modules.Authentication.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccountPortal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DeviceLabel",
                schema: "auth",
                table: "UserSessions",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FamilyName",
                schema: "auth",
                table: "Users",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GivenName",
                schema: "auth",
                table: "Users",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SecurityAlerts",
                schema: "auth",
                table: "Users",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "Title",
                schema: "auth",
                table: "Users",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            // Existing accounts: split the display name at its last space (the display name itself is kept).
            // EXEC: in a generated script the new columns do not exist yet when the batch is compiled.
            migrationBuilder.Sql("""
                EXEC(N'
                UPDATE u SET
                    GivenName = CASE WHEN n.SpaceAt = 0 THEN n.FullName ELSE RTRIM(LEFT(n.FullName, LEN(n.FullName) - n.SpaceAt)) END,
                    FamilyName = CASE WHEN n.SpaceAt = 0 THEN NULL ELSE RIGHT(n.FullName, n.SpaceAt - 1) END
                FROM [auth].[Users] u
                CROSS APPLY (SELECT LTRIM(RTRIM(u.DisplayName)) AS FullName) t
                CROSS APPLY (SELECT t.FullName, CHARINDEX(N'' '', REVERSE(t.FullName)) AS SpaceAt) n
                WHERE LEN(n.FullName) > 0;
                ');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DeviceLabel",
                schema: "auth",
                table: "UserSessions");

            migrationBuilder.DropColumn(
                name: "FamilyName",
                schema: "auth",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "GivenName",
                schema: "auth",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "SecurityAlerts",
                schema: "auth",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "Title",
                schema: "auth",
                table: "Users");
        }
    }
}
