using ChronicTruant.Writer;

namespace ChronicTruant.Simulation;

/// <summary>Хранит прогресс симуляции и запускает очередной день.</summary>
public class SimulationRunner
{
    private readonly DaySimulator _daySimulator;
    private int _day;
    private int _totalPleasure;

    public SimulationRunner(DaySimulator daySimulator)
    {
        _daySimulator = daySimulator;
    }

    public bool IsExpelled { get; private set; }

    public async Task<SimulationProgress> SimulateNextDayAsync(CancellationToken cancellationToken)
    {
        if (IsExpelled)
        {
            throw new InvalidOperationException("Студент отчислен, дальнейшие дни не моделируются.");
        }

        _day++;
        DayResult result = await _daySimulator.SimulateAsync(_day, cancellationToken);
        IsExpelled = result.Expelled;

        _totalPleasure = result.Expelled
            ? 0
            : _totalPleasure + result.Pleasure;

        return new SimulationProgress(
            _day,
            result,
            _totalPleasure,
            (double)_totalPleasure / _day);
    }
}
