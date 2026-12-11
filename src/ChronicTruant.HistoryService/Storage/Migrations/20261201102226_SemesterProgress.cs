using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ChronicTruant.HistoryService.Storage.Migrations
{
    /// <inheritdoc />
    public partial class SemesterProgress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "attended",
                table: "ask_records",
                type: "boolean",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "semesters",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    parameters_semester_days = table.Column<int>(type: "integer", nullable: false),
                    parameters_pie_pleasure = table.Column<int>(type: "integer", nullable: false),
                    parameters_skip_pleasure = table.Column<int>(type: "integer", nullable: false),
                    parameters_random_rule_ask_probability = table.Column<double>(type: "double precision", nullable: false),
                    parameters_max_skip_risk = table.Column<double>(type: "double precision", nullable: false),
                    completed_days = table.Column<int>(type: "integer", nullable: false),
                    total_pleasure = table.Column<int>(type: "integer", nullable: false),
                    is_finished = table.Column<bool>(type: "boolean", nullable: false),
                    is_expelled = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_semesters", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "teacher_rules",
                columns: table => new
                {
                    semester_id = table.Column<Guid>(type: "uuid", nullable: false),
                    subject = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    settings_type = table.Column<int>(type: "integer", nullable: false),
                    settings_subject_a = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    settings_subject_b = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    settings_seed = table.Column<int>(type: "integer", nullable: true),
                    settings_ask_probability = table.Column<double>(type: "double precision", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_teacher_rules", x => new { x.semester_id, x.subject });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "semesters");

            migrationBuilder.DropTable(
                name: "teacher_rules");

            migrationBuilder.DropColumn(
                name: "attended",
                table: "ask_records");
        }
    }
}
