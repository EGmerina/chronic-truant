using ChronicTruant.Contracts;
using ChronicTruant.Teachers;
using ChronicTruant.History;
using ChronicTruant.TeacherService;

namespace ChronicTruant.Tests.Fakes;

/// <summary>Сервис истории в памяти для тестов логики преподавателя.</summary>
public class FakeHistoryClient : IHistoryClient, ChronicTruant.LessonQueue.ILessonPublisher
{
    private readonly Dictionary<(Guid SemesterId, int Day, Subject Subject), RecordAskRequest> _records = [];

    private readonly Dictionary<(Guid, Subject), TeacherRuleSettings> _rules = [];

    public List<(Subject Subject, int Today)> Reads { get; } = [];
    public List<(Guid SemesterId, int Day, Subject Subject, bool Asked)> Writes { get; } = [];

    public void Set(Guid semesterId, int day, Subject subject, bool asked)
    {
        _records[(semesterId, day, subject)] = new RecordAskRequest(asked, true);
    }

    public Task<bool> WasAskedYesterdayAsync(
        Guid semesterId,
        Subject subject,
        int today,
        CancellationToken cancellationToken)
    {
        Reads.Add((subject, today));
        return Task.FromResult(today > 1 && _records[(semesterId, today - 1, subject)].Asked);
    }

    public Task<RecordAskRequest?> FindLessonAsync(Guid semesterId, int day, Subject subject, CancellationToken ct) =>
        Task.FromResult(_records.GetValueOrDefault((semesterId, day, subject)));

    public Task<TeacherRuleSettings> GetOrCreateRuleAsync(Guid semesterId, Subject subject, Func<TeacherRuleSettings> createRule, CancellationToken ct)
    {
        if (!_rules.TryGetValue((semesterId, subject), out var settings))
        {
            _rules[(semesterId, subject)] = settings = createRule();
        }
        return Task.FromResult(settings);
    }

    public Task PublishAsync(Guid semesterId, int day, Subject subject, bool asked, bool attended, CancellationToken cancellationToken)
    {
        Writes.Add((semesterId, day, subject, asked));
        _records[(semesterId, day, subject)] = new RecordAskRequest(asked, attended);
        return Task.CompletedTask;
    }
}
