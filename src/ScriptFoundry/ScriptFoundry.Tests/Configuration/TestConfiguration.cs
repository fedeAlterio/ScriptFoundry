namespace ScriptFoundry.Tests.Configuration;

internal static class TestConfiguration
{
    internal const int UnloadCollectionAttempts = 20;
    internal const int MaximumFuncGenericArguments = 17;
    internal const int BatchScaleScriptCount = 1_000;
    internal const string WorkerDirectory = "worker";
    internal const string WorkerAssemblyName = "ScriptFoundry.Worker.dll";

    internal static IReadOnlyList<string> RegisteredServiceMethods { get; } = Array.AsReadOnly(new[]
    {
        nameof(TestService.Calculate),
        nameof(TestService.CalculateAsync),
        nameof(TestService.IsPositiveAsync),
        nameof(TestService.FailAsync),
        nameof(TestService.NotifyAsync)
    });

    internal static TimeSpan CooperativeTimeout { get; } = TimeSpan.FromMilliseconds(50);

    internal static TimeSpan WorkerTimeout { get; } = TimeSpan.FromSeconds(30);

    internal static TimeSpan ExpiredWorkerTimeout { get; } = TimeSpan.FromTicks(1);

    internal static TimeSpan ServiceDelay { get; } = Timeout.InfiniteTimeSpan;
}
