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

    [Theory]
    [InlineData("LexiLoop.Domain")]
    [InlineData("LexiLoop.Application")]
    [InlineData("LexiLoop.Infrastructure")]
    [InlineData("LexiLoop.Api")]
    [InlineData("LexiLoop.Infrastructure.Tests")]
    public void ApplicationAssembliesDoNotRequireOptionalThesisResearch(string name)
    {
        var assembly = Assembly.Load(name);
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(), reference =>
            reference.Name?.StartsWith("LexiLoop.Research", StringComparison.Ordinal) == true
            || reference.Name == "LexiLoop.DictionaryEvaluation");
        Assert.DoesNotContain(assembly.GetTypes(), type =>
            type.Namespace?.StartsWith("LexiLoop.Research", StringComparison.Ordinal) == true
            || type.Namespace == "LexiLoop.Infrastructure.Dictionary.Evaluation");
    }
}
