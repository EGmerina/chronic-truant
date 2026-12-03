using System.Net;
using ChronicTruant.LessonQueue;
using ChronicTruant.Contracts;
using ChronicTruant.History;
using ChronicTruant.Teachers;
using Microsoft.Extensions.Options;

namespace ChronicTruant.TeacherService;

/// <summary>Решает, спросить ли студента на паре, и публикует результат в очередь.</summary>
public class LessonService
{
    private readonly TeacherFactory _factory;
    private readonly IHistoryClient _history;
    private readonly ILessonPublisher _publisher;
    private readonly ILogger<LessonService> _logger;
    private readonly Subject _subject;
    private readonly Lock _stateLock = new();
    private TeacherSemester? _current;

    public LessonService(
        TeacherFactory factory,
        IHistoryClient history,
        ILessonPublisher publisher,
        IOptions<TeacherOptions> options,
        ILogger<LessonService> logger)
    {
        _factory = factory;
        _history = history;
        _publisher = publisher;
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
        TeacherSemester? cached;
        lock (_stateLock)
        {
            cached = _current?.Id == semesterId ? _current : null;
        }

        if (cached?.NextDay != request.Day)
        {
            // После рестарта или повтора уже принятой пары источником ответа служит история.
            var saved = await _history.FindLessonAsync(semesterId, request.Day, _subject, cancellationToken);
            if (saved is not null)
            {
                if (saved.Attended != request.Attended)
                {
                    throw new HttpRequestException("Для этой пары записана другая посещаемость.", null, HttpStatusCode.Conflict);
                }
                return new LessonResponse(_subject, request.Day, saved.Asked);
            }
        }

        var settings = cached?.Settings;
        if (settings is null)
        {
            settings = await _history.GetOrCreateRuleAsync(semesterId, _subject, GenerateRule, cancellationToken);
            _logger.LogInformation("Семестр {SemesterId}: {Subject} — правило {Rule}", semesterId, _subject, settings);
        }

        var yesterday = await LoadYesterdayAsync(semesterId, settings, request.Day, cancellationToken);
        bool asked;
        lock (_stateLock)
        {
            // Пока читали историю, другой запрос мог сдвинуть генератор или сменить семестр.
            var teacher = _current?.Id == semesterId && _current.NextDay == request.Day
                ? _current.Teacher
                : _factory.Create(_subject, settings, completedDays: request.Day - 1);
            asked = teacher.WillAsk(request.Day, yesterday);
            _current = new TeacherSemester(semesterId, settings, teacher, request.Day + 1);
        }

        await _publisher.PublishAsync(semesterId, request.Day, _subject, asked, request.Attended, cancellationToken);
        return new LessonResponse(_subject, request.Day, asked);
    }

    private TeacherRuleSettings GenerateRule()
    {
        lock (_stateLock)
        {
            return _factory.GenerateRule();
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
