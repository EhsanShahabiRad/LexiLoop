using LexiLoop.Application.Common.Interfaces;

namespace LexiLoop.Infrastructure.Services;

public sealed class SystemDateTimeProvider : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;
}
