using ChronicTruant.Contracts;
using ChronicTruant.History;
using ChronicTruant.Teachers;
using ChronicTruant.TeacherService;
using ChronicTruant.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ChronicTruant.Tests;

/// <summary>Логика сервиса преподавателя без HTTP: правило на семестр, чтение вчерашнего дня, запись в историю.</summary>
public class LessonServiceTests
{
    private const Subject OwnSubject = Subject.English;

    private readonly FakeHistoryClient _history = new();

    private LessonService CreateService(QueueRandom random, Subject? subject = OwnSubject)
    {
        return new LessonService(
            new TeacherFactory(random, randomRuleAskProbability: 0.5),
            _history,
            _history,
            Options.Create(new TeacherOptions { Subject = subject }),
            NullLogger<LessonService>.Instance);
    }

    [Fact]
    public async Task YesterdayAskedRule_AsksExactlyWhenSubjectAWasAskedYesterday()
    {
        Guid semester = Guid.NewGuid();
        LessonService service = CreateService(new QueueRandom(ints: [(int)RuleType.YesterdayAskedRule, (int)Subject.Physics]));
        _history.Set(semester, 1, Subject.Physics, asked: true);
        _history.Set(semester, 2, Subject.Physics, asked: false);

        LessonResponse day2 = await service.HandleAsync(semester, new LessonRequest(2, Attended: true), CancellationToken.None);
        LessonResponse day3 = await service.HandleAsync(semester, new LessonRequest(3, Attended: true), CancellationToken.None);

        Assert.Equal(new LessonResponse(OwnSubject, 2, Asked: true), day2);
        Assert.Equal(new LessonResponse(OwnSubject, 3, Asked: false), day3);
        Assert.Equal([(Subject.Physics, 2), (Subject.Physics, 3)], _history.Reads);
    }

    [Fact]
    public async Task XorRule_ReadsBothSubjectsFromHistory()
    {
        Guid semester = Guid.NewGuid();
        LessonService service = CreateService(new QueueRandom(ints:
            [(int)RuleType.XorSubjectsRule, (int)Subject.Calculus, (int)Subject.Physics]));
        _history.Set(semester, 1, Subject.Calculus, asked: true);
        _history.Set(semester, 1, Subject.Physics, asked: false);

        LessonResponse response = await service.HandleAsync(semester, new LessonRequest(2, Attended: false), CancellationToken.None);

        Assert.True(response.Asked);
        Assert.Equal([(Subject.Calculus, 2), (Subject.Physics, 2)], _history.Reads);
    }

    [Fact]
    public async Task FirstDay_DoesNotReadHistory_AndDeterministicRuleDoesNotAsk()
    {
        LessonService service = CreateService(new QueueRandom(ints: [(int)RuleType.YesterdayAskedRule, (int)Subject.Physics]));

        LessonResponse response = await service.HandleAsync(Guid.NewGuid(), new LessonRequest(1, Attended: true), CancellationToken.None);

        Assert.False(response.Asked);
        Assert.Empty(_history.Reads);
    }

    [Fact]
    public async Task EveryAnswer_IsRecordedToHistory_EvenWhenStudentSkipped()
    {
        Guid semester = Guid.NewGuid();
        LessonService service = CreateService(new QueueRandom(ints: [(int)RuleType.RandomRule, 42]));

        LessonResponse response = await service.HandleAsync(semester, new LessonRequest(1, Attended: false), CancellationToken.None);

        Assert.Equal([(semester, 1, OwnSubject, response.Asked)], _history.Writes);
    }

    [Fact]
    public async Task RandomRule_FollowsItsSeed()
    {
        Guid semester = Guid.NewGuid();
        LessonService service = CreateService(new QueueRandom(ints: [(int)RuleType.RandomRule, 42]));
        Random expectedRandom = new(42);

        for (int day = 1; day <= 10; day++)
        {
            LessonResponse response = await service.HandleAsync(semester, new LessonRequest(day, Attended: true), CancellationToken.None);
            Assert.Equal(expectedRandom.NextDouble() < 0.5, response.Asked);
        }
    }

    [Fact]
    public async Task RepeatedRequestForSameDay_GetsSameAnswer_WithoutNewRandomDraw()
    {
        Guid semester = Guid.NewGuid();
        LessonService service = CreateService(new QueueRandom(ints: [(int)RuleType.RandomRule, 42]));
        Random expectedRandom = new(42);

        LessonResponse first = await service.HandleAsync(semester, new LessonRequest(1, Attended: true), CancellationToken.None);
        LessonResponse repeated = await service.HandleAsync(semester, new LessonRequest(1, Attended: true), CancellationToken.None);
        LessonResponse nextDay = await service.HandleAsync(semester, new LessonRequest(2, Attended: true), CancellationToken.None);

        Assert.Equal(first, repeated);
        Assert.Single(_history.Writes, write => write.Day == 1);
        Assert.Equal(expectedRandom.NextDouble() < 0.5, first.Asked);
        Assert.Equal(expectedRandom.NextDouble() < 0.5, nextDay.Asked);
    }

    [Fact]
    public async Task RuleIsChosenOncePerSemester_AndSemestersAreIndependent()
    {
        Guid first = Guid.NewGuid();
        Guid second = Guid.NewGuid();
        LessonService service = CreateService(new QueueRandom(ints:
        [
            (int)RuleType.YesterdayAskedRule, (int)Subject.Physics,
            (int)RuleType.YesterdayAskedRule, (int)Subject.Calculus
        ]));
        _history.Set(first, 1, Subject.Physics, asked: true);
        _history.Set(second, 1, Subject.Calculus, asked: false);

        await service.HandleAsync(first, new LessonRequest(1, Attended: true), CancellationToken.None);
        await service.HandleAsync(second, new LessonRequest(1, Attended: true), CancellationToken.None);
        LessonResponse firstDay2 = await service.HandleAsync(first, new LessonRequest(2, Attended: true), CancellationToken.None);
        LessonResponse secondDay2 = await service.HandleAsync(second, new LessonRequest(2, Attended: true), CancellationToken.None);

        // Если бы правило выбиралось заново на каждый запрос, очередь случайных чисел кончилась бы раньше.
        Assert.True(firstDay2.Asked);
        Assert.False(secondDay2.Asked);
        Assert.Equal([(Subject.Physics, 2), (Subject.Calculus, 2)], _history.Reads);
    }

    [Fact]
    public void MissingSubject_FailsAtStartup()
    {
        Assert.Throws<InvalidOperationException>(() => CreateService(new QueueRandom(), subject: null));
    }
}
