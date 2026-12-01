namespace ChronicTruant.History;

public class StudentHistory : IReadOnlyStudentHistory
{
    private readonly Dictionary<(int Day, Subject Subject), LessonRecord> _lessons = [];

    public bool Attended(int day, Subject subject) => _lessons[(day, subject)].Attended;

    public bool? WasAsked(int day, Subject subject) => _lessons[(day, subject)].WasAsked;

    public void AddDay(int day, Subject subject, bool attended, bool? wasAsked)
    {
        _lessons[(day, subject)] = new LessonRecord(subject, attended, wasAsked);
    }
}
