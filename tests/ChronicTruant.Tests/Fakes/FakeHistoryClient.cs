using ChronicTruant.History;
using ChronicTruant.TeacherService;

namespace ChronicTruant.Tests.Fakes;

/// <summary>Сервис истории в памяти для тестов логики преподавателя.</summary>
public class FakeHistoryClient : IHistoryClient
{
    private readonly Dictionary<(Guid SemesterId, int Day, Subject Subject), bool> _records = [];

    public List<(Subject Subject, int Today)> Reads { get; } = [];
    public List<(Guid SemesterId, int Day, Subject Subject, bool Asked)> Writes { get; } = [];

    public void Set(Guid semesterId, int day, Subject subject, bool asked)
    {
        _records[(semesterId, day, subject)] = asked;
    }

    public Task<bool> WasAskedYesterdayAsync(
        Guid semesterId,
        Subject subject,
        int today,
        CancellationToken cancellationToken)
    {
        Reads.Add((subject, today));
        return Task.FromResult(today > 1 && _records[(semesterId, today - 1, subject)]);
    }

    public Task RecordAsync(Guid semesterId, int day, Subject subject, bool asked, CancellationToken cancellationToken)
    {
        Writes.Add((semesterId, day, subject, asked));
        _records[(semesterId, day, subject)] = asked;
        return Task.CompletedTask;
    }
}
