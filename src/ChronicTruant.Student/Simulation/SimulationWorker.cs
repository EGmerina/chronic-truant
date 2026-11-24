using ChronicTruant.Writer;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ChronicTruant.Simulation;

/// <summary>Запускает один учебный день с интервалом из настроек, пока семестр не закончится.</summary>
public class SimulationWorker : BackgroundService
{
    private readonly SemesterSession _session;
    private readonly IWriter _writer;
    private readonly IHostApplicationLifetime _applicationLifetime;
    private readonly TimeSpan _dayInterval;

    public SimulationWorker(
        SemesterSession session,
        IWriter writer,
        IHostApplicationLifetime applicationLifetime,
        IOptions<SimulationOptions> options)
    {
        _session = session;
        _writer = writer;
        _applicationLifetime = applicationLifetime;
        _dayInterval = TimeSpan.FromSeconds(options.Value.DayIntervalSeconds);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(_dayInterval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            SimulationProgress progress;
            try
            {
                progress = await _session.SimulateNextDayAsync(stoppingToken);
            }
            catch (Exception exception) when (IsServiceFailure(exception, stoppingToken))
            {
                // Без ответа преподавателя день нельзя закончить честно — останавливаемся.
                _writer.WriteServiceUnavailable(exception.Message);
                _applicationLifetime.StopApplication();
                return;
            }

            _writer.WriteDayResult(progress.Day, progress.Result);
            _writer.WriteProgress(progress);

            if (_session.IsFinished)
            {
                if (!progress.Result.Expelled)
                {
                    _writer.WriteSemesterFinished(progress);
                }

                _applicationLifetime.StopApplication();
                return;
            }
        }
    }

    /// <summary>Сервис не ответил: ошибка HTTP или таймаут (но не остановка самого приложения).</summary>
    private static bool IsServiceFailure(Exception exception, CancellationToken stoppingToken)
    {
        return exception is HttpRequestException
            || (exception is TaskCanceledException && !stoppingToken.IsCancellationRequested);
    }
}
