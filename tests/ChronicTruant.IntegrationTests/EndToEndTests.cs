using System.Net;
using System.Net.Http.Json;
using ChronicTruant.Contracts;
using ChronicTruant.History;
using ChronicTruant.IntegrationTests.Infrastructure;
using ChronicTruant.Simulation;
using ChronicTruant.StudentStrategy;
using ChronicTruant.Student.Teachers;
using ChronicTruant.HistoryService.Storage;
using ChronicTruant.Teachers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ChronicTruant.IntegrationTests;

/// <summary>Студент → 6 сервисов преподавателей → очередь PostgreSQL → сервис истории.</summary>
public class EndToEndTests : IClassFixture<PostgresFixture>
{
    private const int Days = 40;

    private readonly PostgresFixture _postgres;
    private readonly int _baseSeed = TestSystem.BaseSeedWithAllRuleTypes();

    public EndToEndTests(PostgresFixture postgres)
    {
        _postgres = postgres;
    }

    [Fact]
    public async Task Microservices_GiveSameResultAsInMemorySimulation()
    {
        using TestSystem system = new(_postgres, _baseSeed);

        List<SimulationProgress> overHttp = await TestSystem.RunAsync(
            await system.OpenSessionAsync(new RuleGuessingStrategy(), new StudentHistory()),
            Days);
        List<SimulationProgress> inMemory = await TestSystem.RunAsync(
            TestSystem.CreateSession(Guid.NewGuid(), new InMemoryTeachers(_baseSeed), new RuleGuessingStrategy(), new StudentHistory()),
            Days);

        Assert.Equal(inMemory, overHttp);
        Assert.Equal(Days, overHttp.Count);
        Assert.True(overHttp[^1].TotalPleasure > Days, "Стратегия должна что-то прогуливать, иначе тест вырожден.");
    }

    [Fact]
    public async Task HistoryService_HasEveryLesson_ConsistentWithWhatStudentSaw()
    {
        using TestSystem system = new(_postgres, _baseSeed);
        StudentHistory seen = new();
        SemesterSession session = await system.OpenSessionAsync(new RuleGuessingStrategy(), seen);

        await TestSystem.RunAsync(session, Days);
        List<AskRecord> records = await GetRecordsAsync(system, session.Id);

        Assert.Equal(Days * Enum.GetValues<Subject>().Length, records.Count);
        foreach (AskRecord record in records)
        {
            // Был на паре — видел то же, что записано. Прогулял и не вылетел — значит, не спрашивали.
            bool? expected = seen.Attended(record.Day, record.Subject) ? record.Asked : null;
            Assert.Equal(expected, seen.WasAsked(record.Day, record.Subject));
            if (!seen.Attended(record.Day, record.Subject))
            {
                Assert.False(record.Asked);
            }
        }
    }

    [Fact]
    public async Task Expulsion_StopsLessonsAndIsRecordedInHistory()
    {
        using TestSystem system = new(_postgres, _baseSeed);
        SemesterSession session = await system.OpenSessionAsync(new AlwaysSkipStrategy(), new StudentHistory());

        List<SimulationProgress> progress = await TestSystem.RunAsync(session, Days);
        List<AskRecord> records = await GetRecordsAsync(system, session.Id);

        SimulationProgress last = progress[^1];
        Assert.True(last.Result.Expelled);
        Assert.Equal(0, last.TotalPleasure);
        Assert.True(session.IsFinished);

        // Пара, на которой спросили, записана; после неё в этот день пар не было, следующих дней тоже.
        Subject expelledSubject = last.Result.ExpelledSubject!.Value;
        Assert.Contains(new AskRecord(expelledSubject, last.Day, Asked: true), records);
        Assert.Equal(
            Enum.GetValues<Subject>().Where(subject => subject <= expelledSubject),
            records.Where(r => r.Day == last.Day).Select(r => r.Subject));
        Assert.DoesNotContain(records, r => r.Day > last.Day);
    }

    [Fact]
    public async Task TeacherClient_ReceivesOriginalStatusAndReasonFromHistory()
    {
        using TestSystem system = new(_postgres, _baseSeed);
        var ct = CancellationToken.None;
        var unknown = await Assert.ThrowsAsync<HttpRequestException>(() =>
            system.Teachers.AttendLessonAsync(Guid.NewGuid(), Subject.Calculus, 1, true, ct));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Contains("Семестр не найден", unknown.Message);

        var session = await system.OpenSessionAsync(new RuleGuessingStrategy(), new StudentHistory());
        var conflict = await Assert.ThrowsAsync<HttpRequestException>(() =>
            system.Teachers.AttendLessonAsync(session.Id, Subject.Physics, 1, true, ct));
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Contains("расписанию", conflict.Message);
    }

    [Fact]
    public async Task ConcurrentRequestsForSameLesson_RecordOneAnswer()
    {
        using TestSystem system = new(_postgres, _baseSeed);
        var session = await system.OpenSessionAsync(new RuleGuessingStrategy(), new StudentHistory());
        var replies = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            system.Teachers.AttendLessonAsync(session.Id, Subject.Calculus, 1, true, CancellationToken.None)));

        var record = Assert.Single(await GetRecordsAsync(system, session.Id));
        Assert.All(replies, asked => Assert.Equal(record.Asked, asked));
    }

    [Fact]
    public async Task QueuedDay_ReturnsImmediately_AndNextDayWaitsForHistory()
    {
        string database = $"queue_{Guid.NewGuid():N}";
        using var system = new TestSystem(_postgres, _baseSeed, database, startConsumer: false);
        using var history = system.History.CreateClient();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = deadline.Token;

        var session = await system.OpenSessionAsync(new AlwaysAttendStrategy(), new StudentHistory());
        using var calculus = await history.PutAsJsonAsync(HistoryRoutes.RuleFor(session.Id, Subject.Calculus),
            new TeacherRuleSettings(RuleType.YesterdayAskedRule, SubjectA: Subject.English), ct);
        calculus.EnsureSuccessStatusCode();
        using var english = await history.PutAsJsonAsync(HistoryRoutes.RuleFor(session.Id, Subject.English),
            new TeacherRuleSettings(RuleType.RandomRule, Seed: 1, AskProbability: 1), ct);
        english.EnsureSuccessStatusCode();

        await session.SimulateNextDayAsync(ct);
        Assert.True(await system.Teachers.AttendLessonAsync(session.Id, Subject.English, 1, true, ct));
        var conflict = await Assert.ThrowsAsync<HttpRequestException>(() =>
            system.Teachers.AttendLessonAsync(session.Id, Subject.English, 1, false, ct));
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        using (var scope = system.History.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HistoryDbContext>();
            Assert.Equal(6, await db.LessonQueue.CountAsync(ct));
            Assert.False(await db.AskRecords.AnyAsync(ct));
        }

        // Матанализ второго дня зависит именно от вчерашнего английского.
        var next = system.Teachers.AttendLessonAsync(session.Id, Subject.Calculus, 2, true, ct);
        Assert.NotSame(next, await Task.WhenAny(next, Task.Delay(150, ct)));

        using var recovered = _postgres.CreateHistoryService(database);
        using var recoveredClient = recovered.CreateClient();
        Assert.True(await next);
        Assert.Equal(7, (await GetRecordsAsync(system, session.Id)).Count);
    }

    [Theory]
    [InlineData(Subject.DiscreteMath, 15)]
    [InlineData(Subject.English, 16)]
    public async Task ContinueAfterLostResponseAndRestart_MatchesContinuousSemester(Subject interruption, int savedDays)
    {
        string database = $"restart_{Guid.NewGuid():N}";
        var options = new SimulationOptions { SemesterDays = Days };
        Guid id;
        using (var first = new TestSystem(_postgres, _baseSeed, database))
        using (var client = first.History.CreateClient())
        {
            var teachers = new InterruptAfterResponse(first.Teachers, 16, interruption);
            var loader = new SemesterLoader(client, teachers, Options.Create(options));
            SemesterSession session = await loader.OpenAsync(CancellationToken.None);
            id = session.Id;
            await TestSystem.RunAsync(session, 15);
            await Assert.ThrowsAsync<HttpRequestException>(() => session.SimulateNextDayAsync(CancellationToken.None));
        }

        // Новые процессы, другой seed и другие локальные настройки. Правила и прогресс берём из БД.
        using var restarted = new TestSystem(_postgres, _baseSeed + 100, database);
        using var history = restarted.History.CreateClient();
        var resume = new SemesterLoader(history, restarted.Teachers, Options.Create(options with
        {
            StartMode = StartMode.Continue, SemesterDays = 1, PiePleasure = 100, MaxSkipRisk = 1
        }));
        SemesterSession restored = await resume.OpenAsync(CancellationToken.None);
        Assert.Equal(id, restored.Id);
        Assert.Equal(savedDays, restored.ResumedAfterDay);

        List<SimulationProgress> remaining = await TestSystem.RunAsync(restored, Days);
        var reference = TestSystem.CreateSession(Guid.NewGuid(), new InMemoryTeachers(_baseSeed), new RuleGuessingStrategy(), new StudentHistory());
        var continuous = await TestSystem.RunAsync(reference, Days);
        Assert.Equal(continuous.Skip(savedDays), remaining);
        Assert.True(restored.IsFinished);
        Assert.Equal(Days * 6, (await GetRecordsAsync(restarted, id)).Count);
        var next = await resume.OpenAsync(CancellationToken.None);
        Assert.NotEqual(id, next.Id);
        Assert.Null(next.ResumedAfterDay);
    }

    private sealed class InterruptAfterResponse(ITeacherClient teachers, int stopDay, Subject stopSubject) : ITeacherClient
    {
        public async Task<bool> AttendLessonAsync(Guid semesterId, Subject subject, int day, bool attended, CancellationToken ct)
        {
            bool asked = await teachers.AttendLessonAsync(semesterId, subject, day, attended, ct);
            if (day == stopDay && subject == stopSubject)
                throw new HttpRequestException("Ответ потерян после записи в историю.");

            return asked;
        }
    }

    private static async Task<List<AskRecord>> GetRecordsAsync(TestSystem system, Guid semesterId)
    {
        using HttpClient client = system.History.CreateClient();
        return (await client.GetFromJsonAsync<List<AskRecord>>(HistoryRoutes.RecordsFor(semesterId)))!;
    }
}
