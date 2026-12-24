using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolPlatform.Modules.Schools.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccountPortalApplications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SubmittedByUserId",
                schema: "schools",
                table: "SchoolApplications",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_SchoolApplications_ContactEmail",
                schema: "schools",
                table: "SchoolApplications",
                column: "ContactEmail");

            migrationBuilder.CreateIndex(
                name: "IX_SchoolApplications_SubmittedByUserId",
                schema: "schools",
                table: "SchoolApplications",
                column: "SubmittedByUserId");

            // Cross-module reference to the global accounts (see InitialSchools): enforced by the database, not modelled here.
            migrationBuilder.AddForeignKey(
                name: "FK_SchoolApplications_Users_SubmittedByUserId",
                schema: "schools",
                table: "SchoolApplications",
                column: "SubmittedByUserId",
                principalSchema: "auth",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SchoolApplications_Users_SubmittedByUserId",
                schema: "schools",
                table: "SchoolApplications");

            migrationBuilder.DropIndex(
                name: "IX_SchoolApplications_ContactEmail",
                schema: "schools",
                table: "SchoolApplications");

            migrationBuilder.DropIndex(
                name: "IX_SchoolApplications_SubmittedByUserId",
                schema: "schools",
                table: "SchoolApplications");

            migrationBuilder.DropColumn(
                name: "SubmittedByUserId",
                schema: "schools",
                table: "SchoolApplications");
        }
    }
}
