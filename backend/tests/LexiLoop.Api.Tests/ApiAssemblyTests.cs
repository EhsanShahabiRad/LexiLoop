using System.Reflection;

namespace LexiLoop.Api.Tests;

public sealed class ApiAssemblyTests
{
    [Fact]
    public void ApiAssembly_IsLoadable()
    {
        var assembly = Assembly.Load("LexiLoop.Api");

        Assert.Equal("LexiLoop.Api", assembly.GetName().Name);
    }
}
