using ChronicTruant.Writer;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ChronicTruant.Simulation;

/// <summary>Запускает один учебный день с интервалом из настроек, пока семестр не закончится.</summary>
public class SimulationWorker : BackgroundService
{
    private readonly Func<CancellationToken, Task<SemesterSession>> _openSemester;
    private readonly IWriter _writer;
    private readonly IHostApplicationLifetime _applicationLifetime;
    private readonly TimeSpan _dayInterval;

    public SimulationWorker(
        Func<CancellationToken, Task<SemesterSession>> openSemester,
        IWriter writer,
        IHostApplicationLifetime applicationLifetime,
        IOptions<SimulationOptions> options)
    {
        _openSemester = openSemester;
        _writer = writer;
        _applicationLifetime = applicationLifetime;
        _dayInterval = TimeSpan.FromSeconds(options.Value.DayIntervalSeconds);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _writer.WriteStartMessage();
        try
        {
            await RunSemesterAsync(stoppingToken);
        }
        catch (Exception exception) when (IsServiceFailure(exception, stoppingToken))
        {
            string error = exception is HttpRequestException { StatusCode: { } status }
                ? $"HTTP {(int)status}: {exception.Message}"
                : $"Не удалось связаться с сервисом: {exception.Message}";
            _writer.WriteServiceError(error);
            _applicationLifetime.StopApplication();
        }
    }

    private async Task RunSemesterAsync(CancellationToken stoppingToken)
    {
        SemesterSession session = await _openSemester(stoppingToken);
        _writer.WriteSemesterStarted(session.Id, session.ResumedAfterDay);
        using PeriodicTimer timer = new(_dayInterval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            SimulationProgress progress = await session.SimulateNextDayAsync(stoppingToken);
            _writer.WriteDayResult(progress.Day, progress.Result);
            _writer.WriteProgress(progress);

            if (!session.IsFinished)
            {
                continue;
            }

            if (!progress.Result.Expelled)
            {
                _writer.WriteSemesterFinished(progress);
            }

            _applicationLifetime.StopApplication();
            return;
        }
    }

    /// <summary>Сервис не ответил: ошибка HTTP или таймаут (но не остановка самого приложения).</summary>
    private static bool IsServiceFailure(Exception exception, CancellationToken stoppingToken)
    {
        return exception is HttpRequestException
            || (exception is TaskCanceledException && !stoppingToken.IsCancellationRequested);
    }
}
