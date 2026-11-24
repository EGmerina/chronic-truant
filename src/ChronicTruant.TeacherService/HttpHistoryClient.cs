using System.Net.Http.Json;
using ChronicTruant.Contracts;
using ChronicTruant.History;

namespace ChronicTruant.TeacherService;

public class HttpHistoryClient : IHistoryClient
{
    private readonly HttpClient _httpClient;

    public HttpHistoryClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<bool> WasAskedYesterdayAsync(
        Guid semesterId,
        Subject subject,
        int today,
        CancellationToken cancellationToken)
    {
        YesterdayResponse? response = await _httpClient.GetFromJsonAsync<YesterdayResponse>(
            HistoryRoutes.YesterdayFor(semesterId, subject, today),
            cancellationToken);

        return response?.Asked
            ?? throw new HttpRequestException("Сервис истории вернул пустой ответ.");
    }

    public async Task RecordAsync(
        Guid semesterId,
        int day,
        Subject subject,
        bool asked,
        CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await _httpClient.PutAsJsonAsync(
            HistoryRoutes.RecordFor(semesterId, day, subject),
            new RecordAskRequest(asked),
            cancellationToken);

        response.EnsureSuccessStatusCode();
    }
}
