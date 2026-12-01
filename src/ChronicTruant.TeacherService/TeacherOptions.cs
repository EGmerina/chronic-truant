using ChronicTruant.History;

namespace ChronicTruant.TeacherService;

/// <summary>Настройки экземпляра преподавателя (секция "Teacher").</summary>
public class TeacherOptions
{
    public const string SectionName = "Teacher";

    /// <summary>Предмет, который ведёт этот экземпляр сервиса. Обязателен.</summary>
    public Subject? Subject { get; init; }

    public double RandomRuleAskProbability { get; init; } = 0.5;

    /// <summary>Seed генератора правил. Не задан — правила каждый раз разные; задан — воспроизводимые.</summary>
    public int? Seed { get; init; }

    /// <summary>Адрес сервиса истории.</summary>
    public string HistoryServiceUrl { get; init; } = "http://localhost:5100";
}
