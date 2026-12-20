using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace ScriptFoundry;

/// <summary>Thrown by generated code when a script runs too many loop iterations or nests local function calls too deeply.</summary>
public sealed class ScriptExecutionLimitExceededException : ScriptFoundryException
{
    internal ScriptExecutionLimitExceededException(string message) : base(message)
    {
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ThrowIfStepLimitIsExceeded(long steps, long limit)
    {
        if (steps > limit)
        {
            ThrowStepLimitExceeded(limit);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void ThrowIfCallDepthLimitIsExceeded(int depth, int limit)
    {
        if (depth > limit)
        {
            ThrowCallDepthLimitExceeded(limit);
        }
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowStepLimitExceeded(long limit)
    {
        throw ScriptFoundryException.StepLimitExceeded(limit);
    }

    [DoesNotReturn]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ThrowCallDepthLimitExceeded(int limit)
    {
        throw ScriptFoundryException.CallDepthLimitExceeded(limit);
    }
}
