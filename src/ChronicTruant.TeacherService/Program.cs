using ChronicTruant.LessonQueue;
using ChronicTruant.Contracts;
using ChronicTruant.Teachers;
using ChronicTruant.TeacherService;
using Microsoft.Extensions.Options;
using Npgsql;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<TeacherOptions>(builder.Configuration.GetSection(TeacherOptions.SectionName));
builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(
    builder.Configuration.GetConnectionString("LessonQueue") ?? throw new InvalidOperationException("Не задана строка подключения очереди.")));
builder.Services.AddSingleton<ILessonPublisher, LessonPublisher>();
builder.Services.AddProblemDetails();

builder.Services.AddSingleton(serviceProvider =>
{
    TeacherOptions options = serviceProvider.GetRequiredService<IOptions<TeacherOptions>>().Value;
    Random random = options.Seed is int seed ? new Random(seed) : new Random();

    return new TeacherFactory(random, options.RandomRuleAskProbability);
});
builder.Services.AddSingleton<LessonService>();
builder.Services.AddHttpClient<IHistoryClient, HttpHistoryClient>((serviceProvider, client) =>
{
    TeacherOptions options = serviceProvider.GetRequiredService<IOptions<TeacherOptions>>().Value;
    client.BaseAddress = new Uri(options.HistoryServiceUrl);
});

WebApplication app = builder.Build();

// Без предмета сервис бессмыслен — падаем сразу при старте, а не на первом запросе.
LessonService lessons = app.Services.GetRequiredService<LessonService>();

app.MapPost(TeacherRoutes.Lesson, async (
    Guid semesterId,
    LessonRequest request,
    LessonService lessonService,
    CancellationToken cancellationToken) =>
{
    if (request.Day < 1)
    {
        return Results.Problem("День должен быть не меньше 1.", statusCode: StatusCodes.Status400BadRequest);
    }

    try
    {
        return Results.Ok(await lessonService.HandleAsync(semesterId, request, cancellationToken));
    }
    catch (HttpRequestException exception) when (exception.StatusCode is { } status)
    {
        return Results.Problem(exception.Message, statusCode: (int)status);
    }
    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
    {
        return Results.Problem("История не ответила вовремя.", statusCode: StatusCodes.Status504GatewayTimeout);
    }
    catch (HttpRequestException exception)
    {
        return Results.Problem(
            $"Сервис истории недоступен: {exception.Message}",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.MapGet("/", () => Results.Ok(new { lessons.Subject }));
app.MapGet("/health", () => Results.Ok());

app.Run();
