using ChronicTruant.Contracts;

namespace ChronicTruant.Simulation;

public record SimulationOptions
{
    public const string SectionName = "Simulation";

    public StartMode StartMode { get; init; } = StartMode.New;
    public string HistoryServiceUrl { get; init; } = "http://localhost:5100";
    public double DayIntervalSeconds { get; init; } = 5;
    public int SemesterDays { get; init; } = 100;
    public int PiePleasure { get; init; } = 1;
    public int SkipPleasure { get; init; } = 1;
    public double RandomRuleAskProbability { get; init; } = 0.5;
    public int KeyboardPollMilliseconds { get; init; } = 100;
    public double MaxSkipRisk { get; init; } = 0.001;

    public SemesterParameters GetSemesterParameters() =>
        new(SemesterDays, PiePleasure, SkipPleasure, RandomRuleAskProbability, MaxSkipRisk);
}
