using System.Runtime.CompilerServices;

namespace ScriptFoundry;

/// <summary>
/// The loop and local function steps of one script run, shared with the callbacks that run while it is in progress.
/// A script without loops or local functions starts no run, so callbacks it makes the host invoke each start their own;
/// their number is bounded by the script's code, and loops the host itself performs are the host's responsibility.
/// Steps are counted without synchronization: a host that runs callbacks of one run in parallel may see the limit
/// enforced loosely.
/// </summary>
public sealed class ScriptStepBudget
{
    private static readonly AsyncLocal<ScriptStepBudget?> _runInProgress = new();
    private long _steps;
    private volatile bool _runHasEnded;

    private ScriptStepBudget()
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void CountStep(long limit)
    {
        ScriptExecutionLimitExceededException.ThrowIfStepLimitIsExceeded(++_steps, limit);
    }

    public static T Run<T>(Func<ScriptStepBudget, T> body)
    {
        if (TryFindTheBudgetOfTheRunInProgress() is { } budget)
        {
            return body(budget);
        }

        var ownBudget = StartARun();
        try
        {
            return body(ownBudget);
        }
        finally
        {
            ownBudget.EndTheRun();
        }
    }

    public static Task RunTaskAsync(Func<ScriptStepBudget, Task> body)
    {
        return TryFindTheBudgetOfTheRunInProgress() is { } budget ? body(budget) : RunTaskInItsOwnBudgetAsync(body);
    }

    public static Task<T> RunTaskAsync<T>(Func<ScriptStepBudget, Task<T>> body)
    {
        return TryFindTheBudgetOfTheRunInProgress() is { } budget ? body(budget) : RunTaskInItsOwnBudgetAsync(body);
    }

    public static ValueTask RunValueTaskAsync(Func<ScriptStepBudget, ValueTask> body)
    {
        return TryFindTheBudgetOfTheRunInProgress() is { } budget ? body(budget) : RunValueTaskInItsOwnBudgetAsync(body);
    }

    public static ValueTask<T> RunValueTaskAsync<T>(Func<ScriptStepBudget, ValueTask<T>> body)
    {
        return TryFindTheBudgetOfTheRunInProgress() is { } budget ? body(budget) : RunValueTaskInItsOwnBudgetAsync(body);
    }

    private static ScriptStepBudget? TryFindTheBudgetOfTheRunInProgress()
    {
        return _runInProgress.Value is { _runHasEnded: false } budget ? budget : null;
    }

    private static ScriptStepBudget StartARun()
    {
        var budget = new ScriptStepBudget();
        _runInProgress.Value = budget;

        return budget;
    }

    private void EndTheRun()
    {
        _runHasEnded = true;
        _runInProgress.Value = null;
    }

    private static async Task RunTaskInItsOwnBudgetAsync(Func<ScriptStepBudget, Task> body)
    {
        var budget = StartARun();
        try
        {
            await body(budget);
        }
        finally
        {
            budget.EndTheRun();
        }
    }

    private static async Task<T> RunTaskInItsOwnBudgetAsync<T>(Func<ScriptStepBudget, Task<T>> body)
    {
        var budget = StartARun();
        try
        {
            return await body(budget);
        }
        finally
        {
            budget.EndTheRun();
        }
    }

    private static async ValueTask RunValueTaskInItsOwnBudgetAsync(Func<ScriptStepBudget, ValueTask> body)
    {
        var budget = StartARun();
        try
        {
            await body(budget);
        }
        finally
        {
            budget.EndTheRun();
        }
    }

    private static async ValueTask<T> RunValueTaskInItsOwnBudgetAsync<T>(Func<ScriptStepBudget, ValueTask<T>> body)
    {
        var budget = StartARun();
        try
        {
            return await body(budget);
        }
        finally
        {
            budget.EndTheRun();
        }
    }
}
