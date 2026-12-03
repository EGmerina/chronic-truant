using ChronicTruant.Contracts;

namespace ChronicTruant.HistoryService.Storage;

public class SemesterEntity
{
    public Guid Id { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public required SemesterParameters Parameters { get; set; }
    public int CompletedDays { get; set; }
    public int TotalPleasure { get; set; }
    public bool IsFinished { get; set; }
    public bool IsExpelled { get; set; }
}
