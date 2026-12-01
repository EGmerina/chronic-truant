using ChronicTruant.HistoryService;
using ChronicTruant.HistoryService.Storage;
using Microsoft.EntityFrameworkCore;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

string connectionString = builder.Configuration.GetConnectionString("History")
    ?? throw new InvalidOperationException("Не задана строка подключения ConnectionStrings:History.");

builder.Services.AddDbContext<HistoryDbContext>(options => HistoryDbContext.Configure(options, connectionString));
builder.Services.AddProblemDetails();

WebApplication app = builder.Build();

using (IServiceScope scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<HistoryDbContext>().Database.Migrate();
}

app.MapHistoryEndpoints();
app.MapSemesterEndpoints();
app.MapGet("/health", () => Results.Ok());

app.Run();
