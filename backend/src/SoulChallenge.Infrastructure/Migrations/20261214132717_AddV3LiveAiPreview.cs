using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SoulChallenge.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddV3LiveAiPreview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LiveAiClaimedAt",
                table: "Challenges",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LiveAiDueAt",
                table: "Challenges",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PreliminaryAi",
                table: "Challenges",
                type: "jsonb",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Challenges_LiveAiDueAt",
                table: "Challenges",
                column: "LiveAiDueAt",
                filter: "\"LiveAiDueAt\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Challenges_LiveAiDueAt",
                table: "Challenges");

            migrationBuilder.DropColumn(
                name: "LiveAiClaimedAt",
                table: "Challenges");

            migrationBuilder.DropColumn(
                name: "LiveAiDueAt",
                table: "Challenges");

            migrationBuilder.DropColumn(
                name: "PreliminaryAi",
                table: "Challenges");
        }
    }
}
