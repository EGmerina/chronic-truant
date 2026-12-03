using System.Diagnostics;
using ChronicTruant.HistoryService.Storage;
using Microsoft.EntityFrameworkCore;

namespace ChronicTruant.HistoryService;

internal static class QueueReadiness
{
    // Сообщение исчезает из очереди только при коммите записи результата и прогресса.
    public static async Task<bool> WaitAsync(IQueryable<QueuedLesson> pending, CancellationToken ct)
    {
        var elapsed = Stopwatch.StartNew();
        while (await pending.AnyAsync(ct))
        {
            if (elapsed.Elapsed >= TimeSpan.FromSeconds(10))
                return false;
            await Task.Delay(TimeSpan.FromMilliseconds(25), ct);
        }

        return true;
    }

    public static IResult Timeout() => Results.Problem("История ещё обрабатывает результаты пар.",
        statusCode: StatusCodes.Status503ServiceUnavailable);
}
