using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SoulChallenge.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddVersionedV2QuestionBank : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BankVersion",
                table: "Questions",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "1.0.0");

            migrationBuilder.AddColumn<string>(
                name: "BankVersion",
                table: "Challenges",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "1.0.0");

            migrationBuilder.AddColumn<string>(
                name: "SelectionPool",
                table: "Challenges",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "SelectionSeed",
                table: "Challenges",
                type: "bytea",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SelectionHistory",
                columns: table => new
                {
                    ChallengeId = table.Column<Guid>(type: "uuid", nullable: false),
                    BankVersion = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    SequenceFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SetFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ReservationKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    QuestionCodes = table.Column<string[]>(type: "text[]", nullable: false),
                    ReservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ReusedSet = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SelectionHistory", x => x.ChallengeId);
                    table.ForeignKey(
                        name: "FK_SelectionHistory_Challenges_ChallengeId",
                        column: x => x.ChallengeId,
                        principalTable: "Challenges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Questions_BankVersion_Active",
                table: "Questions",
                columns: new[] { "BankVersion", "Active" });

            migrationBuilder.CreateIndex(
                name: "IX_SelectionHistory_BankVersion_CompletedAt",
                table: "SelectionHistory",
                columns: new[] { "BankVersion", "CompletedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SelectionHistory_ReservationKey",
                table: "SelectionHistory",
                column: "ReservationKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SelectionHistory");

            migrationBuilder.DropIndex(
                name: "IX_Questions_BankVersion_Active",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "BankVersion",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "BankVersion",
                table: "Challenges");

            migrationBuilder.DropColumn(
                name: "SelectionPool",
                table: "Challenges");

            migrationBuilder.DropColumn(
                name: "SelectionSeed",
                table: "Challenges");
        }
    }
}
