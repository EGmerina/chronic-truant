using ChronicTruant.History;

namespace ChronicTruant.HistoryService.Storage;

public class QueuedLesson
{
    public long Id { get; set; }
    public Guid SemesterId { get; set; }
    public int Day { get; set; }
    public Subject Subject { get; set; }
    public bool Asked { get; set; }
    public bool Attended { get; set; }
}
