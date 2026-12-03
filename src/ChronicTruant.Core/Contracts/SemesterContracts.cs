using ChronicTruant.History;

namespace ChronicTruant.Contracts;

public enum StartMode { New, Continue }

public record SemesterParameters(int SemesterDays, int PiePleasure, int SkipPleasure,
    double RandomRuleAskProbability, double MaxSkipRisk)
{
    public int PleasureForDay(int skippedLessons) => PiePleasure + skippedLessons * SkipPleasure;
}

public record OpenSemesterRequest(StartMode Mode, SemesterParameters Parameters);
public record SemesterLesson(int Day, Subject Subject, bool Attended, bool Asked);
public record SemesterSnapshot(Guid Id, bool Resumed, SemesterParameters Parameters,
    int CompletedDays, int TotalPleasure, List<SemesterLesson> Lessons);
