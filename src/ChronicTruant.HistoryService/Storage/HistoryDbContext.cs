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

    public DbSet<QueuedLesson> LessonQueue => Set<QueuedLesson>();

    public DbSet<SemesterEntity> Semesters => Set<SemesterEntity>();
    public DbSet<TeacherRuleEntity> TeacherRules => Set<TeacherRuleEntity>();

    public Task<SemesterEntity?> LockSemesterAsync(Guid semesterId, CancellationToken ct) =>
        Semesters.FromSqlInterpolated($"SELECT * FROM semesters WHERE id = {semesterId} FOR UPDATE")
            .SingleOrDefaultAsync(ct);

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
        modelBuilder.Entity<QueuedLesson>().ToTable("lesson_queue")
            .HasIndex(m => new { m.SemesterId, m.Day, m.Subject }).IsUnique();
        modelBuilder.Entity<SemesterEntity>().OwnsOne(s => s.Parameters);
        modelBuilder.Entity<TeacherRuleEntity>().HasKey(r => new { r.SemesterId, r.Subject });
        modelBuilder.Entity<TeacherRuleEntity>().OwnsOne(r => r.Settings);

        // Одна запись на пару: семестр + день + предмет.
        modelBuilder.Entity<AskRecordEntity>()
            .HasKey(r => new { r.SemesterId, r.Day, r.Subject });
    }
}
