using ChronicTruant.History;

namespace ChronicTruant.TeacherService;

/// <summary>
/// Вчерашние данные, загруженные из сервиса истории, в виде IReadOnlyStudentHistory —
/// чтобы правила из Core работали без изменений. Содержит только предметы, нужные правилу.
/// </summary>
public class YesterdaySnapshot : IReadOnlyStudentHistory
{
    private readonly int _yesterday;
    private readonly Dictionary<Subject, bool> _asked;

    public YesterdaySnapshot(int yesterday, Dictionary<Subject, bool> asked)
    {
        _yesterday = yesterday;
        _asked = asked;
    }

    public bool Attended(int day, Subject subject)
    {
        throw new NotSupportedException("Правилам преподавателей посещаемость не нужна.");
    }

    public bool? WasAsked(int day, Subject subject)
    {
        if (day != _yesterday || !_asked.TryGetValue(subject, out bool asked))
        {
            throw new InvalidOperationException(
                $"Правило запросило день {day} по предмету {subject}, но эти данные не загружались.");
        }

        return asked;
    }
}
