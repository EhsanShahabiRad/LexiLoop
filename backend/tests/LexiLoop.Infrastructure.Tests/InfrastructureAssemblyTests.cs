using System.Reflection;

namespace LexiLoop.Infrastructure.Tests;

public sealed class InfrastructureAssemblyTests
{
    [Fact]
    public void InfrastructureAssembly_IsLoadable()
    {
        var assembly = Assembly.Load("LexiLoop.Infrastructure");

        Assert.Equal("LexiLoop.Infrastructure", assembly.GetName().Name);
    }
}
