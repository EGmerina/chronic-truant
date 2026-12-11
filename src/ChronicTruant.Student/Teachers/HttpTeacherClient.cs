using System.Net;
using System.Net.Http.Json;
using ChronicTruant.Contracts;
using ChronicTruant.History;
using Microsoft.Extensions.Options;

namespace ChronicTruant.Student.Teachers;

/// <summary>Вызывает сервис преподавателя нужного предмета по HTTP.</summary>
public class HttpTeacherClient : ITeacherClient
{
    private readonly HttpClient _httpClient;
    private readonly Dictionary<Subject, Uri> _baseUrls;

    public HttpTeacherClient(HttpClient httpClient, IOptions<TeacherServicesOptions> options)
    {
        _httpClient = httpClient;

        Subject[] missing = Enum.GetValues<Subject>()
            .Where(subject => !options.Value.Urls.ContainsKey(subject))
            .ToArray();
        if (missing.Length > 0)
        {
            throw new InvalidOperationException(
                $"Не заданы адреса преподавателей в TeacherServices:Urls для: {string.Join(", ", missing)}.");
        }

        _baseUrls = options.Value.Urls.ToDictionary(pair => pair.Key, pair => new Uri(pair.Value));
    }

    public async Task<bool> AttendLessonAsync(
        Guid semesterId,
        Subject subject,
        int day,
        bool attended,
        CancellationToken cancellationToken)
    {
        Uri url = new(_baseUrls[subject], TeacherRoutes.LessonFor(semesterId));

        using HttpResponseMessage response = await _httpClient.PostAsJsonAsync(
            url,
            new LessonRequest(day, attended),
            cancellationToken);
        await response.EnsureSuccessAsync(cancellationToken);

        LessonResponse? lesson = await response.Content.ReadFromJsonAsync<LessonResponse>(cancellationToken);
        if (lesson is null || lesson.Subject != subject || lesson.Day != day)
        {
            throw new HttpRequestException($"Преподаватель {subject} вернул некорректный ответ.", null, HttpStatusCode.BadGateway);
        }

        return lesson.Asked;
    }
}
