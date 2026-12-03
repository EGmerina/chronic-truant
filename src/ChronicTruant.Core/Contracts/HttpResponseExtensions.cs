using System.Net.Http.Json;
using System.Text.Json;

namespace ChronicTruant.Contracts;

public static class HttpResponseExtensions
{
    public static async Task EnsureSuccessAsync(this HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        if (response.Content.Headers.ContentType?.MediaType == "application/problem+json")
        {
            try
            {
                var problem = await response.Content.ReadFromJsonAsync<Problem>(ct);
                if (!string.IsNullOrWhiteSpace(problem?.Detail))
                {
                    throw new HttpRequestException(problem.Detail, null, response.StatusCode);
                }
            }
            catch (JsonException)
            {
                // Даже некорректное тело ответа не должно скрывать код HTTP.
            }
        }
        response.EnsureSuccessStatusCode();
    }

    private sealed record Problem(string? Detail);
}
