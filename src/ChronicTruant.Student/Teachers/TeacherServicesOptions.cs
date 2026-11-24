using ChronicTruant.History;

namespace ChronicTruant.Student.Teachers;

/// <summary>Адреса сервисов преподавателей (секция "TeacherServices").</summary>
public class TeacherServicesOptions
{
    public const string SectionName = "TeacherServices";

    public double TimeoutSeconds { get; init; } = 5;

    /// <summary>Адрес сервиса для каждого предмета.</summary>
    public Dictionary<Subject, string> Urls { get; init; } = [];
}
