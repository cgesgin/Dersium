using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SchoolPlatform.Modules.Schools.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchools : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "schools");

            migrationBuilder.CreateSequence(
                name: "ApplicationNumbers",
                schema: "schools");

            migrationBuilder.CreateTable(
                name: "Permissions",
                schema: "schools",
                columns: table => new
                {
                    Key = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Permissions", x => x.Key);
                });

            migrationBuilder.CreateTable(
                name: "Schools",
                schema: "schools",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Level = table.Column<int>(type: "int", nullable: false),
                    KurumKodu = table.Column<string>(type: "char(6)", unicode: false, fixedLength: true, maxLength: 6, nullable: false),
                    Il = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Ilce = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Schools", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SchoolApplications",
                schema: "schools",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    SchoolName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Level = table.Column<int>(type: "int", nullable: false),
                    KurumKodu = table.Column<string>(type: "char(6)", unicode: false, fixedLength: true, maxLength: 6, nullable: false),
                    Il = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Ilce = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ContactFullName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ContactTitle = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ContactEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    ContactPhone = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    KvkkAcceptedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SubmissionKey = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    StatusChangedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DecisionNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    SchoolId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchoolApplications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SchoolApplications_Schools_SchoolId",
                        column: x => x.SchoolId,
                        principalSchema: "schools",
                        principalTable: "Schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SchoolMemberships",
                schema: "schools",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OkulId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    JoinedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    StatusChangedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchoolMemberships", x => x.Id);
                    table.UniqueConstraint("AK_SchoolMemberships_OkulId_Id", x => new { x.OkulId, x.Id });
                    table.ForeignKey(
                        name: "FK_SchoolMemberships_Schools_OkulId",
                        column: x => x.OkulId,
                        principalSchema: "schools",
                        principalTable: "Schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SchoolRoles",
                schema: "schools",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OkulId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    IsOwnerRole = table.Column<bool>(type: "bit", nullable: false),
                    Template = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchoolRoles", x => x.Id);
                    table.UniqueConstraint("AK_SchoolRoles_OkulId_Id", x => new { x.OkulId, x.Id });
                    table.ForeignKey(
                        name: "FK_SchoolRoles_Schools_OkulId",
                        column: x => x.OkulId,
                        principalSchema: "schools",
                        principalTable: "Schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SchoolSettings",
                schema: "schools",
                columns: table => new
                {
                    OkulId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TimeZoneId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Locale = table.Column<string>(type: "varchar(16)", unicode: false, maxLength: 16, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchoolSettings", x => x.OkulId);
                    table.ForeignKey(
                        name: "FK_SchoolSettings_Schools_OkulId",
                        column: x => x.OkulId,
                        principalSchema: "schools",
                        principalTable: "Schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SchoolApplicationStatusChanges",
                schema: "schools",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FromStatus = table.Column<int>(type: "int", nullable: true),
                    ToStatus = table.Column<int>(type: "int", nullable: false),
                    ChangedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchoolApplicationStatusChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SchoolApplicationStatusChanges_SchoolApplications_ApplicationId",
                        column: x => x.ApplicationId,
                        principalSchema: "schools",
                        principalTable: "SchoolApplications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Invitations",
                schema: "schools",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OkulId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TokenHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    InvitedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AcceptedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    AcceptedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CancelledAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CancelledByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Invitations", x => x.Id);
                    table.UniqueConstraint("AK_Invitations_OkulId_Id", x => new { x.OkulId, x.Id });
                    table.ForeignKey(
                        name: "FK_Invitations_SchoolRoles_OkulId_RoleId",
                        columns: x => new { x.OkulId, x.RoleId },
                        principalSchema: "schools",
                        principalTable: "SchoolRoles",
                        principalColumns: new[] { "OkulId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Invitations_Schools_OkulId",
                        column: x => x.OkulId,
                        principalSchema: "schools",
                        principalTable: "Schools",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "MembershipRoles",
                schema: "schools",
                columns: table => new
                {
                    MembershipId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OkulId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MembershipRoles", x => new { x.MembershipId, x.RoleId });
                    table.ForeignKey(
                        name: "FK_MembershipRoles_SchoolMemberships_OkulId_MembershipId",
                        columns: x => new { x.OkulId, x.MembershipId },
                        principalSchema: "schools",
                        principalTable: "SchoolMemberships",
                        principalColumns: new[] { "OkulId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_MembershipRoles_SchoolRoles_OkulId_RoleId",
                        columns: x => new { x.OkulId, x.RoleId },
                        principalSchema: "schools",
                        principalTable: "SchoolRoles",
                        principalColumns: new[] { "OkulId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SchoolRolePermissions",
                schema: "schools",
                columns: table => new
                {
                    RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PermissionKey = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    OkulId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SchoolRolePermissions", x => new { x.RoleId, x.PermissionKey });
                    table.ForeignKey(
                        name: "FK_SchoolRolePermissions_Permissions_PermissionKey",
                        column: x => x.PermissionKey,
                        principalSchema: "schools",
                        principalTable: "Permissions",
                        principalColumn: "Key",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SchoolRolePermissions_SchoolRoles_OkulId_RoleId",
                        columns: x => new { x.OkulId, x.RoleId },
                        principalSchema: "schools",
                        principalTable: "SchoolRoles",
                        principalColumns: new[] { "OkulId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "InvitationStatusChanges",
                schema: "schools",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OkulId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InvitationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ToStatus = table.Column<int>(type: "int", nullable: false),
                    ChangedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InvitationStatusChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InvitationStatusChanges_Invitations_OkulId_InvitationId",
                        columns: x => new { x.OkulId, x.InvitationId },
                        principalSchema: "schools",
                        principalTable: "Invitations",
                        principalColumns: new[] { "OkulId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                schema: "schools",
                table: "Permissions",
                columns: new[] { "Key", "Description", "Name", "SortOrder" },
                values: new object[,]
                {
                    { "okul.davetler.yonet", "Okula e-postayla davet gönderir ve davetleri iptal eder.", "Davet gönderme", 30 },
                    { "okul.roller.yonet", "Rolleri oluşturur, düzenler ve rollerin yetkilerini belirler.", "Rolleri ve yetkileri yönetme", 40 },
                    { "okul.uyeler.goruntule", "Okuldaki kullanıcıları ve rollerini görür.", "Üyeleri görüntüleme", 10 },
                    { "okul.uyeler.yonet", "Kullanıcılara rol atar, üyelikleri askıya alır veya yeniden açar.", "Üyelikleri yönetme", 20 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Invitations_OkulId_NormalizedEmail",
                schema: "schools",
                table: "Invitations",
                columns: new[] { "OkulId", "NormalizedEmail" },
                unique: true,
                filter: "[Status] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Invitations_OkulId_RoleId",
                schema: "schools",
                table: "Invitations",
                columns: new[] { "OkulId", "RoleId" });

            migrationBuilder.CreateIndex(
                name: "IX_Invitations_TokenHash",
                schema: "schools",
                table: "Invitations",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InvitationStatusChanges_OkulId_InvitationId",
                schema: "schools",
                table: "InvitationStatusChanges",
                columns: new[] { "OkulId", "InvitationId" });

            migrationBuilder.CreateIndex(
                name: "IX_MembershipRoles_OkulId_MembershipId",
                schema: "schools",
                table: "MembershipRoles",
                columns: new[] { "OkulId", "MembershipId" });

            migrationBuilder.CreateIndex(
                name: "IX_MembershipRoles_OkulId_RoleId",
                schema: "schools",
                table: "MembershipRoles",
                columns: new[] { "OkulId", "RoleId" });

            migrationBuilder.CreateIndex(
                name: "IX_SchoolApplications_KurumKodu_Open",
                schema: "schools",
                table: "SchoolApplications",
                column: "KurumKodu",
                unique: true,
                filter: "[Status] <> 3");

            migrationBuilder.CreateIndex(
                name: "IX_SchoolApplications_Number",
                schema: "schools",
                table: "SchoolApplications",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SchoolApplications_SchoolId",
                schema: "schools",
                table: "SchoolApplications",
                column: "SchoolId");

            migrationBuilder.CreateIndex(
                name: "IX_SchoolApplications_Status_SubmittedAtUtc",
                schema: "schools",
                table: "SchoolApplications",
                columns: new[] { "Status", "SubmittedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_SchoolApplications_SubmissionKey",
                schema: "schools",
                table: "SchoolApplications",
                column: "SubmissionKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SchoolApplicationStatusChanges_ApplicationId",
                schema: "schools",
                table: "SchoolApplicationStatusChanges",
                column: "ApplicationId");

            migrationBuilder.CreateIndex(
                name: "IX_SchoolMemberships_OkulId_UserId",
                schema: "schools",
                table: "SchoolMemberships",
                columns: new[] { "OkulId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SchoolMemberships_UserId",
                schema: "schools",
                table: "SchoolMemberships",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_SchoolRolePermissions_OkulId_RoleId",
                schema: "schools",
                table: "SchoolRolePermissions",
                columns: new[] { "OkulId", "RoleId" });

            migrationBuilder.CreateIndex(
                name: "IX_SchoolRolePermissions_PermissionKey",
                schema: "schools",
                table: "SchoolRolePermissions",
                column: "PermissionKey");

            migrationBuilder.CreateIndex(
                name: "IX_SchoolRoles_OkulId_Name",
                schema: "schools",
                table: "SchoolRoles",
                columns: new[] { "OkulId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Schools_KurumKodu",
                schema: "schools",
                table: "Schools",
                column: "KurumKodu",
                unique: true);

            // Cross-module references to the global user accounts (auth.Users). They are not part of
            // the Schools model (the module does not own users) but the database still enforces them.
            // Restrict: an account with school memberships/invitations cannot be deleted by accident.
            AddUserForeignKey(migrationBuilder, "SchoolMemberships", "UserId");
            AddUserForeignKey(migrationBuilder, "Invitations", "InvitedByUserId");
            AddUserForeignKey(migrationBuilder, "Invitations", "AcceptedByUserId");
            AddUserForeignKey(migrationBuilder, "Invitations", "CancelledByUserId");
        }

        private static void AddUserForeignKey(MigrationBuilder migrationBuilder, string table, string column)
        {
            if (column != "UserId")
            {
                migrationBuilder.CreateIndex(
                    name: $"IX_{table}_{column}",
                    schema: "schools",
                    table: table,
                    column: column);
            }

            migrationBuilder.AddForeignKey(
                name: $"FK_{table}_Users_{column}",
                schema: "schools",
                table: table,
                column: column,
                principalSchema: "auth",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var (table, column) in new[]
            {
                ("SchoolMemberships", "UserId"), ("Invitations", "InvitedByUserId"),
                ("Invitations", "AcceptedByUserId"), ("Invitations", "CancelledByUserId"),
            })
            {
                migrationBuilder.DropForeignKey(name: $"FK_{table}_Users_{column}", schema: "schools", table: table);
            }

            migrationBuilder.DropTable(
                name: "InvitationStatusChanges",
                schema: "schools");

            migrationBuilder.DropTable(
                name: "MembershipRoles",
                schema: "schools");

            migrationBuilder.DropTable(
                name: "SchoolApplicationStatusChanges",
                schema: "schools");

            migrationBuilder.DropTable(
                name: "SchoolRolePermissions",
                schema: "schools");

            migrationBuilder.DropTable(
                name: "SchoolSettings",
                schema: "schools");

            migrationBuilder.DropTable(
                name: "Invitations",
                schema: "schools");

            migrationBuilder.DropTable(
                name: "SchoolMemberships",
                schema: "schools");

            migrationBuilder.DropTable(
                name: "SchoolApplications",
                schema: "schools");

            migrationBuilder.DropTable(
                name: "Permissions",
                schema: "schools");

            migrationBuilder.DropTable(
                name: "SchoolRoles",
                schema: "schools");

            migrationBuilder.DropTable(
                name: "Schools",
                schema: "schools");

            migrationBuilder.DropSequence(
                name: "ApplicationNumbers",
                schema: "schools");
        }
    }
}
