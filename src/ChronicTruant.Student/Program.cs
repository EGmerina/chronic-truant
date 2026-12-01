using Microsoft.Extensions.Configuration;
using ChronicTruant.Simulation;
using ChronicTruant.Student.Teachers;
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
builder.Configuration.AddCommandLine(args, new Dictionary<string, string> { ["--mode"] = "Simulation:StartMode" });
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

builder.Services.AddHttpClient<SemesterLoader>((services, client) =>
{
    client.BaseAddress = new Uri(services.GetRequiredService<IOptions<SimulationOptions>>().Value.HistoryServiceUrl);
    client.Timeout = TimeSpan.FromSeconds(services.GetRequiredService<IOptions<TeacherServicesOptions>>().Value.TimeoutSeconds);
});
builder.Services.AddSingleton<Func<CancellationToken, Task<SemesterSession>>>(services =>
    services.GetRequiredService<SemesterLoader>().OpenAsync);
builder.Services.AddSingleton<IWriter, ConsoleWriter>();

builder.Services.AddHostedService<SimulationWorker>();
builder.Services.AddHostedService<KeyboardStopWorker>();

using IHost host = builder.Build();

await host.RunAsync();
