using ChronicTruant.Writer;

namespace ChronicTruant.Simulation;

/// <summary>Хранит прогресс симуляции и запускает очередной день.</summary>
public class SimulationRunner
{
    private readonly DaySimulator _daySimulator;
    private int _day;
    private int _totalPleasure;

    public SimulationRunner(DaySimulator daySimulator, int completedDays = 0, int totalPleasure = 0)
    {
        _daySimulator = daySimulator;
        _day = completedDays;
        _totalPleasure = totalPleasure;
    }

    public bool IsExpelled { get; private set; }

    public async Task<SimulationProgress> SimulateNextDayAsync(CancellationToken cancellationToken)
    {
        if (IsExpelled)
        {
            throw new InvalidOperationException("Студент отчислен, дальнейшие дни не моделируются.");
        }

        DayResult result = await _daySimulator.SimulateAsync(_day + 1, cancellationToken);
        _day++;
        IsExpelled = result.Expelled;

        _totalPleasure = SemesterRules.TotalAfterDay(_totalPleasure, result.Pleasure, result.Expelled);

        return new SimulationProgress(
            _day,
            result,
            _totalPleasure,
            (double)_totalPleasure / _day);
    }
}
