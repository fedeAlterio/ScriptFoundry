using ScriptFoundry.Tests.Configuration;
using ScriptFoundry.Tests.Helpers;

namespace ScriptFoundry.Tests;

public sealed class IsolationTests
{
    [Fact]
    public async Task ExecutesInSeparateProcess()
    {
        Assert.Equal(24, await IsolationTestHelpers.CreateWorkerRunner().ExecuteAsync<int, int>("return arg0 * 2;", 12, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("test!", await IsolationTestHelpers.CreateWorkerRunner().ExecuteAsync<string, string>("return arg0 + \"!\";", "test", TestConfiguration.WorkerTimeout, isAsync: true, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ReturnsSecurityDiagnostics()
    {
        await Assert.ThrowsAsync<ScriptCompilationException>(() => IsolationTestHelpers.CreateWorkerRunner().ExecuteAsync<int, int>("System.IO.File.Delete(\"no\"); return arg0;", 1, TestConfiguration.WorkerTimeout, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TerminatesWorkerAtDeadline()
    {
        var exception = await Assert.ThrowsAsync<TimeoutException>(() => IsolationTestHelpers.CreateWorkerRunner().ExecuteAsync<int, int>("return arg0;", 1, TestConfiguration.ExpiredWorkerTimeout, cancellationToken: TestContext.Current.CancellationToken));

        Assert.IsAssignableFrom<OperationCanceledException>(exception.InnerException);
    }

    [Fact]
    public async Task HonorsCallerCancellationAndRejectsArbitraryTypes()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => IsolationTestHelpers.CreateWorkerRunner().ExecuteAsync<int, int>("return arg0;", 1, TestConfiguration.WorkerTimeout, cancellationToken: cancel.Token));
        await Assert.ThrowsAsync<ArgumentException>(() => IsolationTestHelpers.CreateWorkerRunner().ExecuteAsync<TestService, int>("return 1;", new(), TestConfiguration.WorkerTimeout, cancellationToken: TestContext.Current.CancellationToken));
    }
}
