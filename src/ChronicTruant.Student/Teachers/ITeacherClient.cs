using ChronicTruant.History;

namespace ChronicTruant.Student.Teachers;

/// <summary>Связь студента с преподавателями: сообщить, пришёл ли он на пару, и узнать, спросили ли его.</summary>
public interface ITeacherClient
{
    Task<bool> AttendLessonAsync(
        Guid semesterId,
        Subject subject,
        int day,
        bool attended,
        CancellationToken cancellationToken);
}
