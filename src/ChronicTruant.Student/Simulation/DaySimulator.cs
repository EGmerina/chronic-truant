using ChronicTruant.History;
using ChronicTruant.Student.Teachers;
using ChronicTruant.StudentStrategy;
using ChronicTruant.Writer;
using Microsoft.Extensions.Options;

namespace ChronicTruant.Simulation;

/// <summary>Один учебный день: стратегия решает, затем студент по очереди обращается к каждому преподавателю.</summary>
public class DaySimulator
{
    private readonly Guid _semesterId;
    private readonly ITeacherClient _teachers;
    private readonly ISkipStrategy _strategy;
    private readonly StudentHistory _history;
    private readonly SimulationOptions _options;

    public DaySimulator(
        Guid semesterId,
        ITeacherClient teachers,
        ISkipStrategy strategy,
        StudentHistory history,
        IOptions<SimulationOptions> options)
    {
        _semesterId = semesterId;
        _teachers = teachers;
        _strategy = strategy;
        _history = history;
        _options = options.Value;
    }

    public async Task<DayResult> SimulateAsync(int day, CancellationToken cancellationToken)
    {
        Subject[] subjects = Enum.GetValues<Subject>();
        bool[] decisions = _strategy.DecideDay(day, _history);

        int pleasure = _options.PiePleasure;

        // Пары идут последовательно: после вылета следующие пары дня уже не обрабатываются.
        for (int i = 0; i < subjects.Length; i++)
        {
            Subject subject = subjects[i];
            bool attended = decisions[i];
            bool wasAsked = await _teachers.AttendLessonAsync(_semesterId, subject, day, attended, cancellationToken);

            if (!attended && wasAsked)
            {
                _history.AddDay(day, subject, attended: false, wasAsked: true);

                return new DayResult(
                    Pleasure: 0,
                    Expelled: true,
                    ExpelledSubject: subject);
            }

            // Прогулял и не спросили — студент этого не видел, поэтому null.
            bool? askedResult = attended
                ? wasAsked
                : null;

            _history.AddDay(day, subject, attended, askedResult);

            if (!attended)
            {
                pleasure += _options.SkipPleasure;
            }
        }

        return new DayResult(
            Pleasure: pleasure,
            Expelled: false,
            ExpelledSubject: null);
    }
}
