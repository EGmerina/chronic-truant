using System.Net;
using System.Net.Http.Json;
using ChronicTruant.Contracts;
using ChronicTruant.History;
using ChronicTruant.HistoryService;
using ChronicTruant.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using ChronicTruant.HistoryService.Storage;
using ChronicTruant.Teachers;

namespace ChronicTruant.IntegrationTests;

/// <summary>HTTP API сервиса истории поверх настоящего PostgreSQL.</summary>
public sealed class HistoryApiTests : IClassFixture<PostgresFixture>, IDisposable
{
    private readonly WebApplicationFactory<HistoryServiceMarker> _service;
    private readonly HttpClient _client;

    public HistoryApiTests(PostgresFixture postgres)
    {
        _service = postgres.CreateHistoryService();
        _client = _service.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _service.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RecordedDay_IsReturnedAsYesterdayOfNextDay(bool asked)
    {
        Guid semester = (await OpenAsync()).Id;
        await RecordAsync(semester, 1, Subject.Calculus, asked);

        YesterdayResponse? response = await _client.GetFromJsonAsync<YesterdayResponse>(
            HistoryRoutes.YesterdayFor(semester, Subject.Calculus, today: 2));

        Assert.Equal(new YesterdayResponse(Subject.Calculus, 1, asked), response);
    }

    [Fact]
    public async Task FirstDay_NobodyWasAskedYesterday()
    {
        Guid semester = (await OpenAsync()).Id;
        YesterdayResponse? response = await _client.GetFromJsonAsync<YesterdayResponse>(
            HistoryRoutes.YesterdayFor(semester, Subject.Calculus, today: 1));

        Assert.Equal(new YesterdayResponse(Subject.Calculus, 0, Asked: false), response);
    }

    [Fact]
    public async Task MissingYesterday_IsNotFound()
    {
        Guid semester = (await OpenAsync()).Id;
        using HttpResponseMessage response = await _client.GetAsync(
            HistoryRoutes.YesterdayFor(semester, Subject.Calculus, today: 5));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RecordingSameValueAgain_IsAccepted()
    {
        Guid semester = (await OpenAsync()).Id;
        await RecordAsync(semester, 1, Subject.Calculus, asked: true);
        await RecordAsync(semester, 1, Subject.Calculus, asked: true);

        Assert.Single(await GetRecordsAsync(semester));
    }

    [Fact]
    public async Task RecordingDifferentValue_IsConflict()
    {
        Guid semester = (await OpenAsync()).Id;
        await RecordAsync(semester, 1, Subject.Calculus, asked: true);

        using HttpResponseMessage response = await _client.PutAsJsonAsync(
            HistoryRoutes.RecordFor(semester, 1, Subject.Calculus),
            new RecordAskRequest(Asked: false, Attended: true));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task InvalidDay_IsBadRequest()
    {
        Guid semester = (await OpenAsync()).Id;
        using HttpResponseMessage response = await _client.PutAsJsonAsync(
            HistoryRoutes.RecordFor(semester, 0, Subject.Calculus),
            new RecordAskRequest(Asked: false, Attended: true));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Semesters_DoNotSeeEachOthersRecords()
    {
        Guid semester = (await OpenAsync()).Id;
        Guid other = (await OpenAsync()).Id;
        await RecordAsync(semester, 1, Subject.Calculus, asked: true);

        using HttpResponseMessage response = await _client.GetAsync(
            HistoryRoutes.YesterdayFor(other, Subject.Calculus, today: 2));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(await GetRecordsAsync(other));
    }

    [Fact]
    public async Task Records_AreReturnedInOrderOfDaysAndLessons()
    {
        Guid semester = (await OpenAsync()).Id;
        foreach (var subject in Enum.GetValues<Subject>())
        {
            await RecordAsync(semester, 1, subject, asked: false);
        }
        await RecordAsync(semester, 2, Subject.Calculus, asked: true);

        var expected = Enum.GetValues<Subject>().Select(s => new AskRecord(s, 1, false))
            .Append(new AskRecord(Subject.Calculus, 2, true));
        Assert.Equal(expected, await GetRecordsAsync(semester));
    }

    [Fact]
    public async Task Continue_SelectsNewestUnfinished_AndSkipsExpelledSemester()
    {
        var first = await OpenAsync(StartMode.Continue);
        Assert.False(first.Resumed);
        var second = await OpenAsync(StartMode.New);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(second.Id, (await OpenAsync(StartMode.Continue)).Id);

        using var expelled = await _client.PutAsJsonAsync(HistoryRoutes.RecordFor(second.Id, 1, Subject.Calculus),
            new RecordAskRequest(Asked: true, Attended: false));
        expelled.EnsureSuccessStatusCode();
        var resumed = await OpenAsync(StartMode.Continue);
        Assert.True(resumed.Resumed);
        Assert.Equal(first.Id, resumed.Id);
    }

    [Fact]
    public async Task LegacyHistory_RemainsReadable_AndRejectsNewLessonsAndRules()
    {
        Guid id = Guid.NewGuid();
        using (var scope = _service.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<HistoryDbContext>();
            db.AskRecords.Add(new AskRecordEntity { SemesterId = id, Day = 1, Subject = Subject.Calculus, Asked = true });
            await db.SaveChangesAsync();
        }

        using var lesson = await _client.PutAsJsonAsync(HistoryRoutes.RecordFor(id, 2, Subject.Calculus),
            new RecordAskRequest(false, true));
        using var rule = await _client.PutAsJsonAsync(HistoryRoutes.RuleFor(id, Subject.Calculus),
            new TeacherRuleSettings(RuleType.RandomRule, Seed: 42));
        Assert.Equal(HttpStatusCode.NotFound, lesson.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, rule.StatusCode);
        Assert.Equal([new AskRecord(Subject.Calculus, 1, true)], await GetRecordsAsync(id));
    }

    [Fact]
    public async Task ConcurrentContinue_OpensOneSemester()
    {
        var snapshots = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => OpenAsync(StartMode.Continue)));
        Assert.Single(snapshots.Select(s => s.Id).Distinct());
        Assert.Single(snapshots, s => !s.Resumed);
    }

    private async Task<SemesterSnapshot> OpenAsync(StartMode mode = StartMode.New)
    {
        var parameters = new SemesterParameters(100, 1, 1, 0.5, 0.001);
        using var response = await _client.PostAsJsonAsync(HistoryRoutes.OpenSemester, new OpenSemesterRequest(mode, parameters));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SemesterSnapshot>())!;
    }

    private async Task RecordAsync(Guid semester, int day, Subject subject, bool asked)
    {
        using HttpResponseMessage response = await _client.PutAsJsonAsync(
            HistoryRoutes.RecordFor(semester, day, subject),
            new RecordAskRequest(asked, Attended: true));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task<List<AskRecord>> GetRecordsAsync(Guid semester)
    {
        return (await _client.GetFromJsonAsync<List<AskRecord>>(HistoryRoutes.RecordsFor(semester)))!;
    }
}
