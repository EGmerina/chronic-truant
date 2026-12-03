using ChronicTruant.History;
using ChronicTruant.Teachers;

namespace ChronicTruant.HistoryService.Storage;

public class TeacherRuleEntity
{
    public Guid SemesterId { get; set; }
    public Subject Subject { get; set; }
    public required TeacherRuleSettings Settings { get; set; }
}
