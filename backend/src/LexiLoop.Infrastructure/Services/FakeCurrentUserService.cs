using LexiLoop.Application.Common.Interfaces;

namespace LexiLoop.Infrastructure.Services;

public sealed class FakeCurrentUserService : ICurrentUserService
{
    public Guid UserId { get; } = Guid.Parse("99999999-9999-9999-9999-999999999999");
}
