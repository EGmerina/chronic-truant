using ChronicTruant.Contracts;
using ChronicTruant.History;
using ChronicTruant.HistoryService.Storage;
using Microsoft.EntityFrameworkCore;

namespace ChronicTruant.HistoryService;

public static class HistoryEndpoints
{
    public static void MapHistoryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPut(HistoryRoutes.Record, RecordAsync);
        app.MapGet(HistoryRoutes.Record, GetLessonAsync);
        app.MapGet(HistoryRoutes.Yesterday, GetYesterdayAsync);
        app.MapGet(HistoryRoutes.Records, GetRecordsAsync);
    }

    /// <summary>
    /// Записывает, спросили ли по предмету в этот день. Повторная запись того же значения
    /// безопасна (запрос можно повторить), другое значение для той же пары — конфликт.
    /// </summary>
    private static async Task<IResult> RecordAsync(
        Guid semesterId,
        int day,
        Subject subject,
        RecordAskRequest request,
        HistoryDbContext db,
        CancellationToken cancellationToken)
    {
        if (day < 1)
        {
            return Results.Problem("День должен быть не меньше 1.", statusCode: StatusCodes.Status400BadRequest);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Запись ответа и завершение дня должны пережить перезапуск как одна операция.
        SemesterEntity? semester = await db.LockSemesterAsync(semesterId, cancellationToken);
        if (semester is null)
        {
            return Results.Problem("Семестр не найден.", statusCode: StatusCodes.Status404NotFound);
        }
        if (request.Attended is not bool attended)
        {
            return Results.Problem("Для сохранения прогресса нужна посещаемость.", statusCode: StatusCodes.Status400BadRequest);
        }

        List<AskRecordEntity> lessons = await db.AskRecords
            .Where(r => r.SemesterId == semesterId && r.Day == day).ToListAsync(cancellationToken);
        var existing = lessons.Find(r => r.Subject == subject);
        if (existing is not null)
        {
            return existing.Asked == request.Asked && existing.Attended == attended
                ? Results.NoContent()
                : Results.Problem("Для этой пары уже записан другой результат.", statusCode: StatusCodes.Status409Conflict);
        }

        if (semester.IsFinished || day != semester.CompletedDays + 1 || (int)subject != lessons.Count)
        {
            return Results.Problem("Пара не соответствует текущему дню и расписанию семестра.", statusCode: StatusCodes.Status409Conflict);
        }

        var record = new AskRecordEntity
        {
            SemesterId = semesterId, Day = day, Subject = subject, Asked = request.Asked, Attended = attended
        };
        db.AskRecords.Add(record);
        lessons.Add(record);
        bool expelled = SemesterRules.IsExpelled(attended, request.Asked);
        if (expelled || lessons.Count == Enum.GetValues<Subject>().Length)
        {
            int skippedLessons = lessons.Count(r => r.Attended == false);
            int pleasure = semester.Parameters.PleasureForDay(skippedLessons);
            semester.TotalPleasure = SemesterRules.TotalAfterDay(semester.TotalPleasure, pleasure, expelled);
            semester.CompletedDays = day;
            semester.IsExpelled = expelled;
            semester.IsFinished = SemesterRules.IsFinished(day, semester.Parameters.SemesterDays, expelled);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Results.NoContent();
    }

    private static async Task<IResult> GetLessonAsync(Guid semesterId, int day, Subject subject,
        HistoryDbContext db, CancellationToken ct)
    {
        var record = await db.AskRecords.FindAsync([semesterId, day, subject], ct);
        if (record is not null)
        {
            return Results.Ok(new RecordAskRequest(record.Asked, record.Attended));
        }
        return await db.Semesters.AnyAsync(s => s.Id == semesterId, ct)
            ? Results.NoContent()
            : Results.Problem("Семестр не найден.", statusCode: StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// «Что было вчера по предмету»: спросили ли по нему в день day - 1.
    /// В первый день семестра считается, что вчера никого не спрашивали.
    /// </summary>
    private static async Task<IResult> GetYesterdayAsync(
        Guid semesterId,
        Subject subject,
        int day,
        HistoryDbContext db,
        CancellationToken cancellationToken)
    {
        if (day < 1)
        {
            return Results.Problem("День должен быть не меньше 1.", statusCode: StatusCodes.Status400BadRequest);
        }

        int yesterday = day - 1;
        if (yesterday == 0)
        {
            return Results.Ok(new YesterdayResponse(subject, yesterday, Asked: false));
        }

        AskRecordEntity? record = await db.AskRecords
            .AsNoTracking()
            .FirstOrDefaultAsync(
                r => r.SemesterId == semesterId && r.Day == yesterday && r.Subject == subject,
                cancellationToken);

        return record is null
            ? Results.Problem(
                $"Нет записи за день {yesterday} по предмету {subject}.",
                statusCode: StatusCodes.Status404NotFound)
            : Results.Ok(new YesterdayResponse(subject, yesterday, record.Asked));
    }

    /// <summary>Все записи семестра — для отладки и тестов.</summary>
    private static async Task<IResult> GetRecordsAsync(
        Guid semesterId,
        HistoryDbContext db,
        CancellationToken cancellationToken)
    {
        List<AskRecordEntity> records = await db.AskRecords
            .AsNoTracking()
            .Where(r => r.SemesterId == semesterId)
            .ToListAsync(cancellationToken);

        // Сортируем уже в памяти: в базе предмет хранится строкой, и SQL отсортировал бы по алфавиту,
        // а нужен порядок пар в дне (порядок в enum Subject).
        return Results.Ok(records
            .OrderBy(r => r.Day)
            .ThenBy(r => r.Subject)
            .Select(r => new AskRecord(r.Subject, r.Day, r.Asked)));
    }
}
