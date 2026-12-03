using System.Net.Http.Json;
using ChronicTruant.Contracts;
using ChronicTruant.History;
using ChronicTruant.HistoryService;
using ChronicTruant.Simulation;
using ChronicTruant.Student.Teachers;
using ChronicTruant.StudentStrategy;
using ChronicTruant.Teachers;
using ChronicTruant.TeacherService;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ChronicTruant.IntegrationTests.Infrastructure;

/// <summary>
/// Вся система в процессе теста: сервис истории на PostgreSQL, 6 сервисов преподавателей
/// и HTTP-клиент студента, который ходит к ним по настоящему HTTP-конвейеру ASP.NET Core.
/// </summary>
public sealed class TestSystem : IDisposable
{
    private static readonly Subject[] Subjects = Enum.GetValues<Subject>();

    private readonly List<IDisposable> _disposables = [];

    public TestSystem(PostgresFixture postgres, int baseSeed, string? database = null, bool startConsumer = true)
    {
        History = postgres.CreateHistoryService(database, startConsumer);
        _disposables.Add(History);

        Dictionary<string, HttpMessageHandler> teacherHandlers = [];
        Dictionary<Subject, string> urls = [];

        foreach (Subject subject in Subjects)
        {
            WebApplicationFactory<TeacherServiceMarker> teacher = CreateTeacher(subject, SeedFor(baseSeed, subject));
            _disposables.Add(teacher);

            string host = $"{subject.ToString().ToLowerInvariant()}.teacher";
            teacherHandlers[host] = teacher.Server.CreateHandler();
            urls[subject] = $"http://{host}";
        }

        HttpClient studentHttp = new(new RoutingHandler(teacherHandlers));
        _disposables.Add(studentHttp);
        Teachers = new HttpTeacherClient(studentHttp, Options.Create(new TeacherServicesOptions { Urls = urls }));
    }

    public WebApplicationFactory<HistoryServiceMarker> History { get; }

    /// <summary>Клиент студента к сервисам преподавателей.</summary>
    public ITeacherClient Teachers { get; }

    public static int SeedFor(int baseSeed, Subject subject) => baseSeed + (int)subject;

    /// <summary>
    /// Первый базовый seed, при котором у преподавателей встречаются все три типа правил.
    /// Так тесты гарантированно проверяют и случайное правило, и правила, читающие историю.
    /// </summary>
    public static int BaseSeedWithAllRuleTypes()
    {
        for (int baseSeed = 1; ; baseSeed++)
        {
            HashSet<RuleType> types = Subjects
                .Select(subject => new TeacherFactory(new Random(SeedFor(baseSeed, subject)), 0.5).GenerateRule().Type)
                .ToHashSet();

            if (types.Count == Enum.GetValues<RuleType>().Length)
            {
                return baseSeed;
            }
        }
    }

    public async Task<SemesterSession> OpenSessionAsync(ISkipStrategy strategy, StudentHistory history)
    {
        using HttpClient client = History.CreateClient();
        var parameters = new SimulationOptions { SemesterDays = 0 }.GetSemesterParameters();
        using var response = await client.PostAsJsonAsync(HistoryRoutes.OpenSemester, new OpenSemesterRequest(StartMode.New, parameters));
        response.EnsureSuccessStatusCode();
        var snapshot = (await response.Content.ReadFromJsonAsync<SemesterSnapshot>())!;
        return CreateSession(snapshot.Id, Teachers, strategy, history);
    }

    public static SemesterSession CreateSession(Guid id, ITeacherClient teachers, ISkipStrategy strategy, StudentHistory history)
    {
        var parameters = new SimulationOptions { SemesterDays = 0 }.GetSemesterParameters();
        DaySimulator simulator = new(id, teachers, strategy, history, parameters);
        return new SemesterSession(id, new SimulationRunner(simulator), parameters.SemesterDays);
    }

    public static async Task<List<SimulationProgress>> RunAsync(SemesterSession session, int days)
    {
        List<SimulationProgress> progress = [];
        while (progress.Count < days && !session.IsFinished)
        {
            progress.Add(await session.SimulateNextDayAsync(CancellationToken.None));
        }

        return progress;
    }

    public void Dispose()
    {
        foreach (IDisposable disposable in Enumerable.Reverse(_disposables))
        {
            disposable.Dispose();
        }
    }

    private WebApplicationFactory<TeacherServiceMarker> CreateTeacher(Subject subject, int seed)
    {
        return new WebApplicationFactory<TeacherServiceMarker>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:LessonQueue", History.Services
                .GetRequiredService<IConfiguration>()["ConnectionStrings:History"]);
            builder.UseSetting("Teacher:Subject", subject.ToString());
            builder.UseSetting("Teacher:Seed", seed.ToString());
            builder.UseSetting("Teacher:HistoryServiceUrl", "http://history");

            // Запросы преподавателя к истории идут в тестовый сервер истории, а не в сеть.
            builder.ConfigureTestServices(services => services
                .AddHttpClient<IHistoryClient, HttpHistoryClient>()
                .ConfigurePrimaryHttpMessageHandler(() => History.Server.CreateHandler()));
        });
    }

    /// <summary>Направляет запрос студента в тестовый сервер преподавателя по имени хоста.</summary>
    private sealed class RoutingHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, HttpMessageInvoker> _invokers;

        public RoutingHandler(Dictionary<string, HttpMessageHandler> handlers)
        {
            _invokers = handlers.ToDictionary(pair => pair.Key, pair => new HttpMessageInvoker(pair.Value));
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return _invokers[request.RequestUri!.Host].SendAsync(request, cancellationToken);
        }
    }
}

/// <summary>Те же преподаватели, но в памяти и без HTTP — эталон для сравнения со всей системой.</summary>
public class InMemoryTeachers : ITeacherClient
{
    private readonly Dictionary<Subject, Teacher> _teachers;
    private readonly StudentHistory _truth = new();

    public InMemoryTeachers(int baseSeed)
    {
        _teachers = Enum.GetValues<Subject>().ToDictionary(
            subject => subject,
            subject => new TeacherFactory(new Random(TestSystem.SeedFor(baseSeed, subject)), 0.5).Create(subject));
    }

    public Task<bool> AttendLessonAsync(Guid semesterId, Subject subject, int day, bool attended, CancellationToken cancellationToken)
    {
        bool asked = _teachers[subject].WillAsk(day, _truth);
        _truth.AddDay(day, subject, attended: true, asked);

        return Task.FromResult(asked);
    }
}

/// <summary>Студент, который прогуливает всё подряд: быстро приводит к вылету.</summary>
public class AlwaysSkipStrategy : ISkipStrategy
{
    public string Name => "Always Skip";

    public bool[] DecideDay(int day, IReadOnlyStudentHistory history)
    {
        return new bool[Enum.GetValues<Subject>().Length];
    }
}
