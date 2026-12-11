using ChronicTruant.Teachers;

namespace ChronicTruant.TeacherService;

/// <summary>Правило и позиция генератора для последовательной обработки текущего семестра.</summary>
internal sealed record TeacherSemester(Guid Id, TeacherRuleSettings Settings, Teacher Teacher, int NextDay);
