using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LexiLoop.Infrastructure.Persistence;

public sealed class LexiLoopDbContextFactory : IDesignTimeDbContextFactory<LexiLoopDbContext>
{
    public LexiLoopDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<LexiLoopDbContext>();
        var connectionString = args.Contains("--offline-model", StringComparer.Ordinal)
            ? "Host=127.0.0.1;Port=1;Database=lexiloop_design_only;Username=design_only;Timeout=1"
            : DatabaseConnectionString.Resolve(Directory.GetCurrentDirectory());

        optionsBuilder.UseNpgsql(
            connectionString,
            npgsqlOptions => npgsqlOptions.MigrationsAssembly(typeof(LexiLoopDbContext).Assembly.FullName));

        return new LexiLoopDbContext(optionsBuilder.Options);
    }
}
