using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ChronicTruant.HistoryService.Storage;

/// <summary>Нужна только инструменту dotnet ef для создания миграций; к базе он при этом не подключается.</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<HistoryDbContext>
{
    public HistoryDbContext CreateDbContext(string[] args)
    {
        DbContextOptionsBuilder<HistoryDbContext> options = new();
        HistoryDbContext.Configure(options, "Host=localhost;Database=history");

        return new HistoryDbContext(options.Options);
    }
}
