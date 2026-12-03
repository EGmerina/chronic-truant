using ChronicTruant.History;

namespace ChronicTruant.Contracts;

/// <summary>Студент сообщает преподавателю, пришёл ли он на пару в этот день.</summary>
public record LessonRequest(int Day, bool Attended);

/// <summary>Ответ преподавателя: спросил ли он студента на этой паре.</summary>
public record LessonResponse(Subject Subject, int Day, bool Asked);

public static class TeacherRoutes
{
    public const string Lesson = "/semesters/{semesterId:guid}/lessons";

    public static string LessonFor(Guid semesterId) => $"/semesters/{semesterId}/lessons";
}
