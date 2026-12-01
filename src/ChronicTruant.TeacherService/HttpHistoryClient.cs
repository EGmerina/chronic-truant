using System.Net;
using System.Net.Http.Json;
using ChronicTruant.Contracts;
using ChronicTruant.History;
using ChronicTruant.Teachers;

namespace ChronicTruant.TeacherService;

public class HttpHistoryClient(HttpClient httpClient) : IHistoryClient
{
    public async Task<bool> WasAskedYesterdayAsync(Guid semesterId, Subject subject, int today, CancellationToken ct)
    {
        using var response = await httpClient.GetAsync(HistoryRoutes.YesterdayFor(semesterId, subject, today), ct);
        return (await ReadAsync<YesterdayResponse>(response, ct)).Asked;
    }

    public async Task<RecordAskRequest?> FindLessonAsync(Guid semesterId, int day, Subject subject, CancellationToken ct)
    {
        using var response = await httpClient.GetAsync(HistoryRoutes.RecordFor(semesterId, day, subject), ct);
        return response.StatusCode == HttpStatusCode.NoContent ? null : await ReadAsync<RecordAskRequest>(response, ct);
    }

    public async Task<TeacherRuleSettings> GetOrCreateRuleAsync(Guid semesterId, Subject subject,
        Func<TeacherRuleSettings> createRule, CancellationToken ct)
    {
        string route = HistoryRoutes.RuleFor(semesterId, subject);
        using var existing = await httpClient.GetAsync(route, ct);
        if (existing.StatusCode != HttpStatusCode.NoContent)
        {
            return await ReadAsync<TeacherRuleSettings>(existing, ct);
        }

        using var created = await httpClient.PutAsJsonAsync(route, createRule(), ct);
        return await ReadAsync<TeacherRuleSettings>(created, ct);
    }

    public async Task RecordAsync(Guid semesterId, int day, Subject subject, bool asked, bool attended, CancellationToken ct)
    {
        using var response = await httpClient.PutAsJsonAsync(HistoryRoutes.RecordFor(semesterId, day, subject),
            new RecordAskRequest(asked, attended), ct);
        await response.EnsureSuccessAsync(ct);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct) where T : class
    {
        await response.EnsureSuccessAsync(ct);
        return await response.Content.ReadFromJsonAsync<T>(ct)
            ?? throw new HttpRequestException("История вернула пустой ответ.", null, HttpStatusCode.BadGateway);
    }
}
