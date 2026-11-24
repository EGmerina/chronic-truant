using System.Net;
using System.Net.Http.Json;
using ChronicTruant.Contracts;
using ChronicTruant.History;
using ChronicTruant.HistoryService;
using ChronicTruant.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ChronicTruant.IntegrationTests;

/// <summary>HTTP API сервиса истории поверх настоящего PostgreSQL.</summary>
public sealed class HistoryApiTests : IClassFixture<PostgresFixture>, IDisposable
{
    private readonly WebApplicationFactory<HistoryServiceMarker> _service;
    private readonly HttpClient _client;
    private readonly Guid _semester = Guid.NewGuid();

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
        await RecordAsync(_semester, 3, Subject.Physics, asked);

        YesterdayResponse? response = await _client.GetFromJsonAsync<YesterdayResponse>(
            HistoryRoutes.YesterdayFor(_semester, Subject.Physics, today: 4));

        Assert.Equal(new YesterdayResponse(Subject.Physics, 3, asked), response);
    }

    [Fact]
    public async Task FirstDay_NobodyWasAskedYesterday()
    {
        YesterdayResponse? response = await _client.GetFromJsonAsync<YesterdayResponse>(
            HistoryRoutes.YesterdayFor(_semester, Subject.Calculus, today: 1));

        Assert.Equal(new YesterdayResponse(Subject.Calculus, 0, Asked: false), response);
    }

    [Fact]
    public async Task MissingYesterday_IsNotFound()
    {
        using HttpResponseMessage response = await _client.GetAsync(
            HistoryRoutes.YesterdayFor(_semester, Subject.Calculus, today: 5));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task RecordingSameValueAgain_IsAccepted()
    {
        await RecordAsync(_semester, 1, Subject.English, asked: true);
        await RecordAsync(_semester, 1, Subject.English, asked: true);

        Assert.Single(await GetRecordsAsync(_semester));
    }

    [Fact]
    public async Task RecordingDifferentValue_IsConflict()
    {
        await RecordAsync(_semester, 1, Subject.English, asked: true);

        using HttpResponseMessage response = await _client.PutAsJsonAsync(
            HistoryRoutes.RecordFor(_semester, 1, Subject.English),
            new RecordAskRequest(Asked: false));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task InvalidDay_IsBadRequest()
    {
        using HttpResponseMessage response = await _client.PutAsJsonAsync(
            HistoryRoutes.RecordFor(_semester, 0, Subject.English),
            new RecordAskRequest(Asked: false));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Semesters_DoNotSeeEachOthersRecords()
    {
        Guid other = Guid.NewGuid();
        await RecordAsync(_semester, 1, Subject.Physics, asked: true);

        using HttpResponseMessage response = await _client.GetAsync(
            HistoryRoutes.YesterdayFor(other, Subject.Physics, today: 2));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Empty(await GetRecordsAsync(other));
    }

    [Fact]
    public async Task Records_AreReturnedInOrderOfDaysAndLessons()
    {
        // По алфавиту было бы English, LinearAlgebra, Physics; по порядку пар — LinearAlgebra, Physics, English.
        await RecordAsync(_semester, 2, Subject.English, asked: false);
        await RecordAsync(_semester, 1, Subject.English, asked: true);
        await RecordAsync(_semester, 1, Subject.Physics, asked: true);
        await RecordAsync(_semester, 1, Subject.LinearAlgebra, asked: false);

        Assert.Equal(
            [
                new AskRecord(Subject.LinearAlgebra, 1, false),
                new AskRecord(Subject.Physics, 1, true),
                new AskRecord(Subject.English, 1, true),
                new AskRecord(Subject.English, 2, false)
            ],
            await GetRecordsAsync(_semester));
    }

    private async Task RecordAsync(Guid semester, int day, Subject subject, bool asked)
    {
        using HttpResponseMessage response = await _client.PutAsJsonAsync(
            HistoryRoutes.RecordFor(semester, day, subject),
            new RecordAskRequest(asked));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private async Task<List<AskRecord>> GetRecordsAsync(Guid semester)
    {
        return (await _client.GetFromJsonAsync<List<AskRecord>>(HistoryRoutes.RecordsFor(semester)))!;
    }
}
