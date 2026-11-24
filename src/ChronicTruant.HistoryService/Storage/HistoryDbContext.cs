using ChronicTruant.History;
using Microsoft.EntityFrameworkCore;

namespace ChronicTruant.HistoryService.Storage;

public class HistoryDbContext : DbContext
{
    public HistoryDbContext(DbContextOptions<HistoryDbContext> options)
        : base(options)
    {
    }

    public DbSet<AskRecordEntity> AskRecords => Set<AskRecordEntity>();

    public static void Configure(DbContextOptionsBuilder options, string connectionString)
    {
        options
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention();
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Предметы хранятся строками, чтобы таблицу можно было читать глазами.
        configurationBuilder.Properties<Subject>().HaveConversion<string>().HaveMaxLength(32);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Одна запись на пару: семестр + день + предмет.
        modelBuilder.Entity<AskRecordEntity>()
            .HasKey(r => new { r.SemesterId, r.Day, r.Subject });
    }
}
