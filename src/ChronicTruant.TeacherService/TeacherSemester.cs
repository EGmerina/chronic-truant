using ChronicTruant.Teachers;

namespace ChronicTruant.TeacherService;

/// <summary>Состояние преподавателя в одном семестре: скрытое правило и уже данные ответы.</summary>
public class TeacherSemester
{
    public TeacherSemester(TeacherRuleSettings settings, Teacher teacher)
    {
        Settings = settings;
        Teacher = teacher;
    }

    public TeacherRuleSettings Settings { get; }
    public Teacher Teacher { get; }

    /// <summary>Ответы по дням: повторный запрос за тот же день получает тот же ответ.</summary>
    public Dictionary<int, bool> Answers { get; } = [];

    /// <summary>Запросы одного семестра обрабатываются по одному.</summary>
    public SemaphoreSlim Lock { get; } = new(1, 1);
}
