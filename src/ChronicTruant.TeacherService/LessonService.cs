using ChronicTruant.Contracts;
using ChronicTruant.History;
using ChronicTruant.Teachers;
using Microsoft.Extensions.Options;

namespace ChronicTruant.TeacherService;

/// <summary>Решает, спросить ли студента на паре, и записывает результат в сервис истории.</summary>
public class LessonService
{
    private readonly TeacherFactory _factory;
    private readonly IHistoryClient _history;
    private readonly ILogger<LessonService> _logger;
    private readonly Subject _subject;
    private readonly Dictionary<Guid, TeacherSemester> _semesters = [];
    private readonly Lock _semestersLock = new();

    public LessonService(
        TeacherFactory factory,
        IHistoryClient history,
        IOptions<TeacherOptions> options,
        ILogger<LessonService> logger)
    {
        _factory = factory;
        _history = history;
        _logger = logger;
        _subject = options.Value.Subject
            ?? throw new InvalidOperationException("Не задан предмет преподавателя: Teacher:Subject.");
    }

    public Subject Subject => _subject;

    public async Task<LessonResponse> HandleAsync(
        Guid semesterId,
        LessonRequest request,
        CancellationToken cancellationToken)
    {
        TeacherSemester semester = GetOrCreateSemester(semesterId);

        await semester.Lock.WaitAsync(cancellationToken);
        try
        {
            if (!semester.Answers.TryGetValue(request.Day, out bool asked))
            {
                IReadOnlyStudentHistory yesterday = await LoadYesterdayAsync(
                    semesterId,
                    semester.Settings,
                    request.Day,
                    cancellationToken);

                asked = semester.Teacher.WillAsk(request.Day, yesterday);
                semester.Answers[request.Day] = asked;
            }

            // Запись идемпотентна, поэтому при повторном запросе её безопасно отправить ещё раз.
            await _history.RecordAsync(semesterId, request.Day, _subject, asked, cancellationToken);

            return new LessonResponse(_subject, request.Day, asked);
        }
        finally
        {
            semester.Lock.Release();
        }
    }

    /// <summary>Правило на семестр выбирается при первом обращении и дальше не меняется.</summary>
    private TeacherSemester GetOrCreateSemester(Guid semesterId)
    {
        lock (_semestersLock)
        {
            if (!_semesters.TryGetValue(semesterId, out TeacherSemester? semester))
            {
                TeacherRuleSettings settings = _factory.GenerateRule();
                semester = new TeacherSemester(settings, _factory.Create(_subject, settings));
                _semesters[semesterId] = semester;

                _logger.LogInformation(
                    "Семестр {SemesterId}: {Subject} — правило {Rule}",
                    semesterId,
                    _subject,
                    settings);
            }

            return semester;
        }
    }

    /// <summary>Загружает из сервиса истории вчерашние данные по предметам, от которых зависит правило.</summary>
    private async Task<IReadOnlyStudentHistory> LoadYesterdayAsync(
        Guid semesterId,
        TeacherRuleSettings settings,
        int day,
        CancellationToken cancellationToken)
    {
        Dictionary<Subject, bool> asked = [];

        // В первый день правила ничего не спрашивают у истории: «вчера никого не спрашивали».
        if (day > 1)
        {
            foreach (Subject subject in new[] { settings.SubjectA, settings.SubjectB }.OfType<Subject>())
            {
                asked[subject] = await _history.WasAskedYesterdayAsync(semesterId, subject, day, cancellationToken);
            }
        }

        return new YesterdaySnapshot(day - 1, asked);
    }
}
