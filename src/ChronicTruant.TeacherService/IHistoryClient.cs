using ChronicTruant.History;

namespace ChronicTruant.TeacherService;

/// <summary>Доступ преподавателя к сервису истории.</summary>
public interface IHistoryClient
{
    /// <summary>Спрашивали ли по предмету вчера (относительно дня today).</summary>
    Task<bool> WasAskedYesterdayAsync(Guid semesterId, Subject subject, int today, CancellationToken cancellationToken);

    Task RecordAsync(Guid semesterId, int day, Subject subject, bool asked, CancellationToken cancellationToken);
}
