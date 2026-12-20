using System.Reflection;
using System.Runtime.CompilerServices;

namespace ScriptFoundry.Tests;

public sealed class JitOptimizationTests
{
    [Fact]
    public async Task LoadsEveryGeneratedMethodWithoutJitOptimizationsIncludingAsyncStateMachines()
    {
        var definitions = new[]
        {
            ScriptDefinition.Create<Func<int, int>>("sync", "var total = 0; for (var i = 0; i < x; i++) { total += i; } return total;", "x"),
            ScriptDefinition.Create<Func<Task<int>, Task<int>>>("async", "var value = await pending; return value * 2;", "pending")
        };
        using var batch = new SafeCompiler().CompileBatch(definitions, TestContext.Current.CancellationToken);
        var synchronous = batch.GetFunction<Func<int, int>>("sync");
        var asynchronous = batch.GetFunction<Func<Task<int>, Task<int>>>("async");

        Assert.Equal(6, synchronous(4));
        Assert.Equal(10, await asynchronous(Task.FromResult(5)));
        var generatedMethods = GeneratedMethodsOf(synchronous.Method.DeclaringType!.Assembly);
        Assert.Contains(generatedMethods, method => method.Name == nameof(IAsyncStateMachine.MoveNext));
        Assert.All(generatedMethods, method => Assert.True(method.MethodImplementationFlags.HasFlag(MethodImplAttributes.NoOptimization), method.DeclaringType + "." + method.Name));
    }

    private static MethodBase[] GeneratedMethodsOf(Assembly assembly)
    {
        const BindingFlags everyDeclaredMember = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        return assembly
            .GetTypes()
            .SelectMany(type => type.GetMethods(everyDeclaredMember).Cast<MethodBase>().Concat(type.GetConstructors(everyDeclaredMember)))
            .ToArray();
    }
}
