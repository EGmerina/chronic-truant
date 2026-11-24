using ChronicTruant.History;
using ChronicTruant.Simulation;
using ChronicTruant.Student.Teachers;
using ChronicTruant.StudentStrategy;
using ChronicTruant.Writer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

// appsettings.json копируется рядом со сборкой, поэтому конфиг читается оттуда, откуда бы ни запускали.
HostApplicationBuilder builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});
builder.Logging.ClearProviders();
builder.Services.Configure<HostOptions>(options =>
    options.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.StopHost);

builder.Services.Configure<SimulationOptions>(
    builder.Configuration.GetSection(SimulationOptions.SectionName));
builder.Services.Configure<TeacherServicesOptions>(
    builder.Configuration.GetSection(TeacherServicesOptions.SectionName));

builder.Services.AddHttpClient<ITeacherClient, HttpTeacherClient>((serviceProvider, client) =>
{
    TeacherServicesOptions options = serviceProvider.GetRequiredService<IOptions<TeacherServicesOptions>>().Value;
    client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
});

builder.Services.AddSingleton<ISkipStrategy>(serviceProvider =>
{
    SimulationOptions options = serviceProvider.GetRequiredService<IOptions<SimulationOptions>>().Value;
    return new RuleGuessingStrategy(options.RandomRuleAskProbability, options.MaxSkipRisk);
});
builder.Services.AddSingleton<IWriter, ConsoleWriter>();

// Каждый запуск — новый семестр со своим id: по нему преподаватели и история различают семестры.
builder.Services.AddSingleton(serviceProvider =>
{
    IOptions<SimulationOptions> options = serviceProvider.GetRequiredService<IOptions<SimulationOptions>>();
    Guid semesterId = Guid.NewGuid();

    DaySimulator simulator = new(
        semesterId,
        serviceProvider.GetRequiredService<ITeacherClient>(),
        serviceProvider.GetRequiredService<ISkipStrategy>(),
        new StudentHistory(),
        options);

    return new SemesterSession(semesterId, new SimulationRunner(simulator), options.Value.SemesterDays);
});

builder.Services.AddHostedService<SimulationWorker>();
builder.Services.AddHostedService<KeyboardStopWorker>();

using IHost host = builder.Build();

IWriter writer = host.Services.GetRequiredService<IWriter>();
writer.WriteStartMessage();
writer.WriteSemesterStarted(host.Services.GetRequiredService<SemesterSession>().Id);

await host.RunAsync();
