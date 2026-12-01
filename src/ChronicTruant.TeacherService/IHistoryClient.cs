using ChronicTruant.Contracts;
using ChronicTruant.Teachers;
using ChronicTruant.History;

namespace ChronicTruant.TeacherService;

/// <summary>Доступ преподавателя к сервису истории.</summary>
public interface IHistoryClient
{
    /// <summary>Спрашивали ли по предмету вчера (относительно дня today).</summary>
    Task<bool> WasAskedYesterdayAsync(Guid semesterId, Subject subject, int today, CancellationToken cancellationToken);

    Task<RecordAskRequest?> FindLessonAsync(Guid semesterId, int day, Subject subject, CancellationToken ct);

    Task<TeacherRuleSettings> GetOrCreateRuleAsync(Guid semesterId, Subject subject, Func<TeacherRuleSettings> createRule, CancellationToken cancellationToken);

    Task RecordAsync(Guid semesterId, int day, Subject subject, bool asked, bool attended, CancellationToken cancellationToken);
}
