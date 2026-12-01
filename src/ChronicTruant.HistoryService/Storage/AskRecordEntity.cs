using ChronicTruant.History;

namespace ChronicTruant.HistoryService.Storage;

/// <summary>Спросили ли в такой-то день семестра по такому-то предмету.</summary>
public class AskRecordEntity
{
    public Guid SemesterId { get; set; }
    public int Day { get; set; }
    public Subject Subject { get; set; }
    public bool? Attended { get; set; }
    public bool Asked { get; set; }
}
