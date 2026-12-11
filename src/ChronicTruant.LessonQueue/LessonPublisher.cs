using System.Net;
using ChronicTruant.History;
using Npgsql;

namespace ChronicTruant.LessonQueue;

public interface ILessonPublisher
{
    Task PublishAsync(Guid semesterId, int day, Subject subject, bool asked, bool attended, CancellationToken ct);
}

public sealed class LessonPublisher(NpgsqlDataSource queue) : ILessonPublisher
{
    public async Task PublishAsync(Guid semesterId, int day, Subject subject, bool asked, bool attended, CancellationToken ct)
    {
        await using var command = queue.CreateCommand("SELECT enqueue_lesson($1, $2, $3, $4, $5)");
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = semesterId });
        command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = day });
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = subject.ToString() });
        command.Parameters.Add(new NpgsqlParameter<bool> { TypedValue = asked });
        command.Parameters.Add(new NpgsqlParameter<bool> { TypedValue = attended });

        try
        {
            await command.ExecuteNonQueryAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState is "P0002" or "P0001" or "22023")
        {
            var status = ex.SqlState switch
            {
                "P0002" => HttpStatusCode.NotFound,
                "22023" => HttpStatusCode.BadRequest,
                _ => HttpStatusCode.Conflict
            };
            throw new HttpRequestException(ex.MessageText, ex, status);
        }
        catch (NpgsqlException ex)
        {
            throw new HttpRequestException("Очередь результатов недоступна.", ex, HttpStatusCode.ServiceUnavailable);
        }
    }
}
