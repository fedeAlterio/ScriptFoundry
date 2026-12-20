using ScriptFoundry.Tests.Configuration;

namespace ScriptFoundry.Tests.Helpers;

internal static class IsolationTestHelpers
{
    public static IsolatedScriptRunner CreateWorkerRunner()
    {
        var assemblyPath = Path.Combine(AppContext.BaseDirectory, TestConfiguration.WorkerDirectory, TestConfiguration.WorkerAssemblyName);
        var options = new IsolatedScriptOptions
        {
            Timeout = TestConfiguration.WorkerTimeout
        };

        return new IsolatedScriptRunner(assemblyPath, options);
    }
}
