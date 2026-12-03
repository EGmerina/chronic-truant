using ChronicTruant.History;
using ChronicTruant.HistoryService.Storage;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ChronicTruant.HistoryService;

public sealed class LessonQueueWorker(IServiceScopeFactory scopes, ILogger<LessonQueueWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await ProcessNextAsync(stoppingToken))
                    await Task.Delay(TimeSpan.FromMilliseconds(50), stoppingToken);
            }
            catch (Exception ex) when (ex is NpgsqlException or DbUpdateException or TimeoutException)
            {
                logger.LogError(ex, "Ошибка обработки очереди. Сообщение будет прочитано повторно.");
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
        }
    }

    private async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HistoryDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Другой обработчик должен дождаться первой пары, иначе он может завершить день раньше времени.
        var lesson = await db.LessonQueue
            .FromSqlRaw("SELECT * FROM lesson_queue ORDER BY id LIMIT 1 FOR UPDATE")
            .AsTracking().FirstOrDefaultAsync(ct);
        if (lesson is null)
            return false;

        var semester = await db.LockSemesterAsync(lesson.SemesterId, ct)
            ?? throw new InvalidOperationException("Семестр сообщения очереди не найден.");
        db.AskRecords.Add(new AskRecordEntity
        {
            SemesterId = lesson.SemesterId, Day = lesson.Day, Subject = lesson.Subject,
            Asked = lesson.Asked, Attended = lesson.Attended
        });

        bool expelled = SemesterRules.IsExpelled(lesson.Attended, lesson.Asked);
        if (expelled || (int)lesson.Subject == Enum.GetValues<Subject>().Length - 1)
        {
            int skipped = await db.AskRecords.CountAsync(r => r.SemesterId == lesson.SemesterId
                && r.Day == lesson.Day && r.Attended == false, ct);
            if (!lesson.Attended)
                skipped++;

            int pleasure = semester.Parameters.PleasureForDay(skipped);
            semester.TotalPleasure = SemesterRules.TotalAfterDay(semester.TotalPleasure, pleasure, expelled);
            semester.CompletedDays = lesson.Day;
            semester.IsExpelled = expelled;
            semester.IsFinished = SemesterRules.IsFinished(lesson.Day, semester.Parameters.SemesterDays, expelled);
        }

        db.LessonQueue.Remove(lesson);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }
}
