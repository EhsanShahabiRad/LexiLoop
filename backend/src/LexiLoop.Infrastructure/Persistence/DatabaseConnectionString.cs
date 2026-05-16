using DotNetEnv;
using Microsoft.Extensions.Configuration;

namespace LexiLoop.Infrastructure.Persistence;

internal static class DatabaseConnectionString
{
    private const string ConnectionStringName = "LexiLoopDb";
    private const string EnvironmentVariableName = "DATABASE_CONNECTION_STRING";

    public static string Resolve(IConfiguration configuration, string startPath)
    {
        LoadEnvironmentFile(startPath);

        var connectionString =
            configuration.GetConnectionString(ConnectionStringName)
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__LexiLoopDb")
            ?? Environment.GetEnvironmentVariable(EnvironmentVariableName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Database connection string is missing. Set DATABASE_CONNECTION_STRING in backend/.env or ConnectionStrings:LexiLoopDb in configuration.");
        }

        return connectionString;
    }

    public static string Resolve(string startPath)
    {
        LoadEnvironmentFile(startPath);

        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__LexiLoopDb")
            ?? Environment.GetEnvironmentVariable(EnvironmentVariableName);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Database connection string is missing. Set DATABASE_CONNECTION_STRING in backend/.env or ConnectionStrings__LexiLoopDb.");
        }

        return connectionString;
    }

    private static void LoadEnvironmentFile(string startPath)
    {
        var envPath = FindEnvironmentFile(startPath);

        if (envPath is not null)
        {
            Env.Load(envPath);
        }
    }

    private static string? FindEnvironmentFile(string startPath)
    {
        var directory = Directory.Exists(startPath)
            ? new DirectoryInfo(startPath)
            : new FileInfo(startPath).Directory;

        while (directory is not null)
        {
            var envPath = Path.Combine(directory.FullName, ".env");

            if (File.Exists(envPath))
            {
                return envPath;
            }

            var backendEnvPath = Path.Combine(directory.FullName, "backend", ".env");

            if (File.Exists(backendEnvPath))
            {
                return backendEnvPath;
            }

            directory = directory.Parent;
        }

        return null;
    }
}
