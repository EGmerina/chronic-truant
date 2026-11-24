namespace ChronicTruant.Simulation;

/// <summary>Идущий семестр: его id передаётся преподавателям в каждом запросе.</summary>
public class SemesterSession
{
    private readonly SimulationRunner _runner;
    private readonly int _semesterDays;

    public SemesterSession(Guid id, SimulationRunner runner, int semesterDays)
    {
        Id = id;
        _runner = runner;
        _semesterDays = semesterDays;
    }

    public Guid Id { get; }

    /// <summary>Семестр закончен: студент вылетел или прошёл последний день (SemesterDays = 0 — без ограничения).</summary>
    public bool IsFinished { get; private set; }

    public async Task<SimulationProgress> SimulateNextDayAsync(CancellationToken cancellationToken)
    {
        if (IsFinished)
        {
            throw new InvalidOperationException("Семестр уже закончен.");
        }

        SimulationProgress progress = await _runner.SimulateNextDayAsync(cancellationToken);
        IsFinished = progress.Result.Expelled
            || (_semesterDays > 0 && progress.Day >= _semesterDays);

        return progress;
    }
}
