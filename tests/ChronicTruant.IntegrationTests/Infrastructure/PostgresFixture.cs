using ChronicTruant.HistoryService;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;

namespace ChronicTruant.IntegrationTests.Infrastructure;

/// <summary>
/// Один контейнер PostgreSQL на класс тестов. Каждый сервис истории получает свою чистую базу,
/// поэтому тесты не видят данных друг друга.
/// </summary>
public class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17").Build();

    public Task InitializeAsync()
    {
        return _container.StartAsync();
    }

    public Task DisposeAsync()
    {
        return _container.DisposeAsync().AsTask();
    }

    /// <summary>Сервис истории в памяти процесса теста (настоящий HTTP-конвейер), с отдельной базой.</summary>
    public WebApplicationFactory<HistoryServiceMarker> CreateHistoryService(string? database = null, bool startConsumer = true)
    {
        NpgsqlConnectionStringBuilder connection = new(_container.GetConnectionString())
        {
            Database = database ?? $"test_{Guid.NewGuid():N}"
        };

        return new WebApplicationFactory<HistoryServiceMarker>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:History", connection.ConnectionString);
                if (!startConsumer)
                    builder.ConfigureTestServices(services => services.Remove(services.Single(d =>
                        d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(LessonQueueWorker))));
            });
    }
}
