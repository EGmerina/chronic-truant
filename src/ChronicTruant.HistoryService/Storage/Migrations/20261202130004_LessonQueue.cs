using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ChronicTruant.HistoryService.Storage.Migrations
{
    /// <inheritdoc />
    public partial class LessonQueue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lesson_queue",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    semester_id = table.Column<Guid>(type: "uuid", nullable: false),
                    day = table.Column<int>(type: "integer", nullable: false),
                    subject = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    asked = table.Column<bool>(type: "boolean", nullable: false),
                    attended = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lesson_queue", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_lesson_queue_semester_id_day_subject",
                table: "lesson_queue",
                columns: new[] { "semester_id", "day", "subject" },
                unique: true);

            // До и после обработки сообщение представляет одну и ту же принятую пару.
            // Проверки порядка и повторов должны видеть обе стороны атомарного переноса.
            migrationBuilder.Sql("""
                CREATE VIEW accepted_lessons AS
                    SELECT semester_id, day, subject, asked, attended FROM lesson_queue
                    UNION ALL
                    SELECT semester_id, day, subject, asked, attended FROM ask_records;

                CREATE FUNCTION enqueue_lesson(sid uuid, lesson_day int, course text, was_asked bool, present bool)
                RETURNS void LANGUAGE plpgsql AS $$
                DECLARE
                    schedule CONSTANT text[] := ARRAY['Calculus', 'LinearAlgebra', 'DiscreteMath',
                                                      'Programming', 'Physics', 'English'];
                    slot int := array_position(schedule, course);
                    semester semesters%ROWTYPE;
                    existing accepted_lessons%ROWTYPE;
                    previous_day int := lesson_day;
                    previous_course text := schedule[slot - 1];
                BEGIN
                    IF lesson_day < 1 OR slot IS NULL THEN
                        RAISE EXCEPTION 'Некорректный день или предмет.' USING ERRCODE = '22023';
                    END IF;

                    SELECT * INTO semester FROM semesters WHERE id = sid FOR UPDATE;
                    IF NOT FOUND THEN
                        RAISE EXCEPTION 'Семестр не найден.' USING ERRCODE = 'P0002';
                    END IF;

                    SELECT * INTO existing FROM accepted_lessons
                    WHERE semester_id = sid AND day = lesson_day AND subject = course;
                    IF FOUND THEN
                        IF existing.asked = was_asked AND existing.attended = present THEN
                            RETURN;
                        END IF;
                        RAISE EXCEPTION 'Для этой пары уже записан другой результат.';
                    END IF;

                    IF slot = 1 THEN
                        previous_day := lesson_day - 1;
                        previous_course := schedule[cardinality(schedule)];
                    END IF;
                    IF semester.is_finished
                       OR (semester.parameters_semester_days > 0 AND lesson_day > semester.parameters_semester_days)
                       OR (previous_day > 0 AND NOT EXISTS (
                           SELECT FROM accepted_lessons WHERE semester_id = sid AND day = previous_day
                               AND subject = previous_course AND (attended OR NOT asked)
                       )) THEN
                        RAISE EXCEPTION 'Пара не соответствует текущему дню и расписанию семестра.';
                    END IF;

                    INSERT INTO lesson_queue (semester_id, day, subject, asked, attended)
                    VALUES (sid, lesson_day, course, was_asked, present);
                END;
                $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION enqueue_lesson(uuid, int, text, bool, bool); DROP VIEW accepted_lessons;");
            migrationBuilder.DropTable(
                name: "lesson_queue");
        }
    }
}
