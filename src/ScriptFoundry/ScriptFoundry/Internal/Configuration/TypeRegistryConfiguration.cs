using System.Collections.ObjectModel;
using System.Reflection;

namespace ScriptFoundry;

internal static class TypeRegistryConfiguration
{
    internal static ReadOnlyCollection<Type> DefaultTypes { get; } = Array.AsReadOnly(new[]
    {
        typeof(void),
        typeof(bool),
        typeof(byte),
        typeof(sbyte),
        typeof(short),
        typeof(ushort),
        typeof(int),
        typeof(uint),
        typeof(long),
        typeof(ulong),
        typeof(float),
        typeof(double),
        typeof(decimal),
        typeof(char),
        typeof(string),
        typeof(Task),
        typeof(ValueTask),
        typeof(CancellationToken),
        typeof(ScriptExecutionLimitExceededException),
        typeof(ScriptStepBudget)
    });

    internal static ReadOnlyCollection<MethodInfo> DefaultMethods { get; } = Array.AsReadOnly(new[]
        {
            typeof(ScriptExecutionLimitExceededException).GetMethod(nameof(ScriptExecutionLimitExceededException.ThrowIfStepLimitIsExceeded))!,
            typeof(ScriptExecutionLimitExceededException).GetMethod(nameof(ScriptExecutionLimitExceededException.ThrowIfCallDepthLimitIsExceeded))!,
            typeof(ScriptStepBudget).GetMethod(nameof(ScriptStepBudget.CountStep))!
        }
        .Concat(typeof(ScriptStepBudget)
            .GetMethods()
            .Where(method => method.IsStatic && method.DeclaringType == typeof(ScriptStepBudget)))
        .ToArray());
}
