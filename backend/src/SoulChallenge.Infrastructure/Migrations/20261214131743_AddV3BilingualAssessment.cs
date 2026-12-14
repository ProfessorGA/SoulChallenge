using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SoulChallenge.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddV3BilingualAssessment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AiEnabled",
                table: "Settings",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AiProvider",
                table: "Settings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ApprovedRevisionId",
                table: "Reveals",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ApprovedRevisionId",
                table: "Reports",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DraftRevisionId",
                table: "Reports",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Commentary",
                table: "ReportRevisions",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceRevisionId",
                table: "ReportRevisions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TranslationAllowanceUsed",
                table: "Presented",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Language",
                table: "Challenges",
                type: "character varying(2)",
                maxLength: 2,
                nullable: false,
                defaultValue: "en");

            migrationBuilder.AddColumn<string>(
                name: "PreliminarySummary",
                table: "Challenges",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TimingMode",
                table: "Challenges",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AiEnabled",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "AiProvider",
                table: "Settings");

            migrationBuilder.DropColumn(
                name: "ApprovedRevisionId",
                table: "Reveals");

            migrationBuilder.DropColumn(
                name: "ApprovedRevisionId",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "DraftRevisionId",
                table: "Reports");

            migrationBuilder.DropColumn(
                name: "Commentary",
                table: "ReportRevisions");

            migrationBuilder.DropColumn(
                name: "SourceRevisionId",
                table: "ReportRevisions");

            migrationBuilder.DropColumn(
                name: "TranslationAllowanceUsed",
                table: "Presented");

            migrationBuilder.DropColumn(
                name: "Language",
                table: "Challenges");

            migrationBuilder.DropColumn(
                name: "PreliminarySummary",
                table: "Challenges");

            migrationBuilder.DropColumn(
                name: "TimingMode",
                table: "Challenges");
        }
    }
}
