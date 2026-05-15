using LexiLoop.Domain.Model.Common;

namespace LexiLoop.Domain.Tests;

public sealed class DomainAssemblyTests
{
    [Fact]
    public void DomainAssembly_IsLoadable()
    {
        Assert.Equal("LexiLoop.Domain", typeof(BaseEntity).Assembly.GetName().Name);
    }
}
