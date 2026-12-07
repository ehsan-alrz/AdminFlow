
using System.Reflection;
using NetArchTest.Rules;
using Xunit;

namespace AdminFlow.ArchitectureTests;

public class CleanArchitectureTests
{
    [Fact]
    public void Domain_ShouldNot_DependOn_OuterLayers()
    {
        var result = Types
            .InAssembly(Assembly.Load("AdminFlow.Domain"))
            .ShouldNot()
            .HaveDependencyOnAny(
                "AdminFlow.Application",
                "AdminFlow.Infrastructure",
                "AdminFlow.API")
            .GetResult();

        Assert.True(result.IsSuccessful);
    }

    [Fact]
    public void Application_ShouldNot_DependOn_InfrastructureOrAPI()
    {
        var result = Types
            .InAssembly(Assembly.Load("AdminFlow.Application"))
            .ShouldNot()
            .HaveDependencyOnAny(
                "AdminFlow.Infrastructure",
                "AdminFlow.API")
            .GetResult();

        Assert.True(result.IsSuccessful);
    }

    [Fact]
    public void Infrastructure_ShouldNot_DependOn_API()
    {
        var result = Types
            .InAssembly(Assembly.Load("AdminFlow.Infrastructure"))
            .ShouldNot()
            .HaveDependencyOn("AdminFlow.API")
            .GetResult();

        Assert.True(result.IsSuccessful);
    }
}
