using System.Diagnostics;
using System.Text;

namespace ScriptFoundry;

internal static class WorkerProcessHelpers
{
    public static async Task<IsolatedScriptResponse> ExecuteWorkerAsync(this Process process, WorkerMessage payload, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var deadline = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        cancellationToken.ThrowIfCancellationRequested();
        process.StartWorker();

        try
        {
            return await process.ExchangeWorkerMessageAsync(payload, linked.Token);
        }
        catch (OperationCanceledException exception) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw ScriptFoundryException.WorkerTimedOut(exception);
        }
        finally
        {
            await process.TerminateWorkerIfRunningAsync();
        }
    }

    public static Process CreateWorkerProcess(this WorkerAssemblyPath workerAssemblyPath, string dotnetHostPath)
    {
        var startInfo = new ProcessStartInfo(dotnetHostPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        startInfo.ArgumentList.Add(workerAssemblyPath.Value);

        return new Process
        {
            StartInfo = startInfo
        };
    }

    public static void StartWorker(this Process process)
    {
        var started = process.Start();

        if (!started)
        {
            throw ScriptFoundryException.WorkerDidNotStart();
        }
    }

    public static async Task<IsolatedScriptResponse> ExchangeWorkerMessageAsync(this Process process, WorkerMessage payload, CancellationToken cancellationToken)
    {
        var output = process.StandardOutput.ReadBoundedMessageAsync(cancellationToken);
        var errors = process.StandardError.ReadBoundedMessageAsync(cancellationToken);
        await process.StandardInput.WriteAsync(payload.Value.AsMemory(), cancellationToken);
        process.StandardInput.Close();
        await process.WaitForExitAsync(cancellationToken);
        var responseText = await output;
        var errorText = await errors;

        if (process.ExitCode != 0)
        {
            throw ScriptFoundryException.WorkerExited(process.ExitCode, errorText);
        }

        return new WorkerMessage(responseText).ReadWorkerResponse();
    }

    public static async Task TerminateWorkerIfRunningAsync(this Process process)
    {
        if (process.HasExited)
        {
            return;
        }

        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) when (process.HasExited)
        {
            // The process may exit between checking its state and requesting termination.
        }

        await process.WaitForExitAsync(CancellationToken.None);
    }
}
