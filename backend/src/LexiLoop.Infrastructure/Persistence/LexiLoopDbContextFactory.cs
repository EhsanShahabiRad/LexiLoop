using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LexiLoop.Infrastructure.Persistence;

public sealed class LexiLoopDbContextFactory : IDesignTimeDbContextFactory<LexiLoopDbContext>
{
    public LexiLoopDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<LexiLoopDbContext>();
        var connectionString = DatabaseConnectionString.Resolve(Directory.GetCurrentDirectory());

        optionsBuilder.UseNpgsql(
            connectionString,
            npgsqlOptions => npgsqlOptions.MigrationsAssembly(typeof(LexiLoopDbContext).Assembly.FullName));

        return new LexiLoopDbContext(optionsBuilder.Options);
    }
}
