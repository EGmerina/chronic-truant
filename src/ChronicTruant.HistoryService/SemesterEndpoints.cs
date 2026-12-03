using ChronicTruant.Contracts;
using ChronicTruant.History;
using ChronicTruant.HistoryService.Storage;
using ChronicTruant.Teachers;
using Microsoft.EntityFrameworkCore;

namespace ChronicTruant.HistoryService;

public static class SemesterEndpoints
{
    public static void MapSemesterEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(HistoryRoutes.OpenSemester, OpenAsync);
        app.MapGet(HistoryRoutes.Rule, GetRuleAsync);
        app.MapPut(HistoryRoutes.Rule, GetOrCreateRuleAsync);
    }

    private static async Task<IResult> OpenAsync(OpenSemesterRequest request, HistoryDbContext db, CancellationToken ct)
    {
        if (!Enum.IsDefined(request.Mode) || request.Parameters is not { SemesterDays: >= 0 })
            return Results.BadRequest();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        SemesterEntity? semester = null;
        if (request.Mode == StartMode.Continue)
        {
            // Только запросы continue согласуют выбор последнего незавершённого семестра.
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(17001, 1)", ct);
            while (true)
            {
                semester = await db.Semesters.AsNoTracking().Where(s => !s.IsFinished)
                    .OrderByDescending(s => s.StartedAt).ThenByDescending(s => s.Id).FirstOrDefaultAsync(ct);
                if (semester is null)
                    break;

                // Пока ждём обработчик, строка семестра должна оставаться свободной.
                var pending = db.LessonQueue.Where(m => m.SemesterId == semester.Id);
                if (!await QueueReadiness.WaitAsync(pending, ct))
                    return QueueReadiness.Timeout();

                semester = await db.Semesters.AsNoTracking().SingleAsync(s => s.Id == semester.Id, ct);
                if (!semester.IsFinished)
                    break;
            }
        }

        bool resumed = semester is not null;
        if (semester is null)
        {
            semester = new SemesterEntity
            {
                Id = Guid.NewGuid(), StartedAt = DateTimeOffset.UtcNow, Parameters = request.Parameters
            };
            db.Semesters.Add(semester);
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);

        List<SemesterLesson> lessons = await db.AskRecords
            .Where(r => r.SemesterId == semester.Id && r.Day <= semester.CompletedDays)
            .Select(r => new SemesterLesson(r.Day, r.Subject, r.Attended!.Value, r.Asked))
            .ToListAsync(ct);
        return Results.Ok(new SemesterSnapshot(semester.Id, resumed, semester.Parameters,
            semester.CompletedDays, semester.TotalPleasure, lessons));
    }

    private static async Task<IResult> GetRuleAsync(Guid semesterId, Subject subject, HistoryDbContext db, CancellationToken ct)
    {
        var rule = await db.TeacherRules.FindAsync([semesterId, subject], ct);
        return rule is null ? Results.NoContent() : Results.Ok(rule.Settings);
    }

    private static async Task<IResult> GetOrCreateRuleAsync(Guid semesterId, Subject subject,
        TeacherRuleSettings candidate, HistoryDbContext db, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.LockSemesterAsync(semesterId, ct) is null)
        {
            return Results.Problem("Семестр не найден.", statusCode: StatusCodes.Status404NotFound);
        }

        var existing = await db.TeacherRules.FindAsync([semesterId, subject], ct);
        if (existing is not null)
        {
            return Results.Ok(existing.Settings);
        }

        db.TeacherRules.Add(new TeacherRuleEntity { SemesterId = semesterId, Subject = subject, Settings = candidate });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Results.Ok(candidate);
    }
}
