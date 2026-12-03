using ChronicTruant.History;
using ChronicTruant.Student.Teachers;
using ChronicTruant.Teachers;

namespace ChronicTruant.Tests.Fakes;

/// <summary>
/// Преподаватели и сервис истории в памяти, без HTTP: правила спрашивают по «настоящей» истории,
/// где записано, спросили ли по каждой паре, даже прогулянной.
/// </summary>
public class LocalTeacherClient : ITeacherClient
{
    private readonly Dictionary<Subject, Teacher> _teachers;
    private readonly StudentHistory _truth = new();

    public LocalTeacherClient(IEnumerable<Teacher> teachers)
    {
        _teachers = teachers.ToDictionary(teacher => teacher.Subject);
    }

    public List<(Subject Subject, int Day, bool Attended)> Calls { get; } = [];

    public IReadOnlyStudentHistory Truth => _truth;

    public Task<bool> AttendLessonAsync(
        Guid semesterId,
        Subject subject,
        int day,
        bool attended,
        CancellationToken cancellationToken)
    {
        Calls.Add((subject, day, attended));

        bool asked = _teachers[subject].WillAsk(day, _truth);
        _truth.AddDay(day, subject, attended: true, asked);

        return Task.FromResult(asked);
    }
}

/// <summary>Преподаватели, которые не отвечают: как будто сервис недоступен.</summary>
public class FailingTeacherClient : ITeacherClient
{
    public Task<bool> AttendLessonAsync(
        Guid semesterId,
        Subject subject,
        int day,
        bool attended,
        CancellationToken cancellationToken)
    {
        throw new HttpRequestException("Connection refused");
    }
}
