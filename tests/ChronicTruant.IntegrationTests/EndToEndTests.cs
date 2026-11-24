using System.Net.Http.Json;
using ChronicTruant.Contracts;
using ChronicTruant.History;
using ChronicTruant.IntegrationTests.Infrastructure;
using ChronicTruant.Simulation;
using ChronicTruant.StudentStrategy;

namespace ChronicTruant.IntegrationTests;

/// <summary>Студент → 6 сервисов преподавателей → сервис истории → PostgreSQL, всё по HTTP.</summary>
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
            TestSystem.CreateSession(system.Teachers, new RuleGuessingStrategy(), new StudentHistory()),
            Days);
        List<SimulationProgress> inMemory = await TestSystem.RunAsync(
            TestSystem.CreateSession(new InMemoryTeachers(_baseSeed), new RuleGuessingStrategy(), new StudentHistory()),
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
        SemesterSession session = TestSystem.CreateSession(system.Teachers, new RuleGuessingStrategy(), seen);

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
        SemesterSession session = TestSystem.CreateSession(system.Teachers, new AlwaysSkipStrategy(), new StudentHistory());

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

    private static async Task<List<AskRecord>> GetRecordsAsync(TestSystem system, Guid semesterId)
    {
        using HttpClient client = system.History.CreateClient();
        return (await client.GetFromJsonAsync<List<AskRecord>>(HistoryRoutes.RecordsFor(semesterId)))!;
    }
}
