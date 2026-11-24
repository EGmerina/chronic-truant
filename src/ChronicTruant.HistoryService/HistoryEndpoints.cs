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

        AskRecordEntity? existing = await db.AskRecords.FindAsync([semesterId, day, subject], cancellationToken);
        if (existing is not null)
        {
            return existing.Asked == request.Asked
                ? Results.NoContent()
                : Results.Problem(
                    $"Для дня {day} по предмету {subject} уже записано другое значение.",
                    statusCode: StatusCodes.Status409Conflict);
        }

        db.AskRecords.Add(new AskRecordEntity
        {
            SemesterId = semesterId,
            Day = day,
            Subject = subject,
            Asked = request.Asked
        });
        await db.SaveChangesAsync(cancellationToken);

        return Results.NoContent();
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
