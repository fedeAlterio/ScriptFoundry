using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace ScriptFoundry;

public partial class ScriptFoundryException
{
    public static void ThrowIfNull([NotNull] object? value, [CallerArgumentExpression(nameof(value))] string? parameterName = null)
    {
        if (value is null)
        {
            throw ScriptFoundryException.MissingArgument(parameterName);
        }
    }

    internal static void ThrowIfReceiverInScopeIsMissing(ScriptSignature signature)
    {
        if (signature.FirstParameterMembersAreInScope && signature.Parameters.Count == 0)
        {
            throw InvalidParameterCount();
        }
    }

    public static void ThrowIfDelegateIsNotFunc(Type delegateType)
    {
        ThrowIfNull(delegateType);

        var isFunc = delegateType.IsRuntimeFunc();
        if (!isFunc)
        {
            throw InvalidDelegate();
        }
    }

    public static void ThrowIfTimeoutIsNotPositive(TimeSpan timeout)
    {
        if (timeout <= TimeSpan.Zero)
        {
            throw ScriptFoundryException.InvalidTimeout();
        }
    }

    public static void ThrowIfOptionsAreInvalid(SafeCompilerOptions options)
    {
        ThrowIfNull(options);

        var hasInvalidLimits = options.MaxSourceLength <= 0 || options.MaxAstNodes <= 0 || options.MaxAstDepth <= 0;
        var exceedsSupportedDepth = options.MaxAstDepth > CompilerConfiguration.MaximumAstDepth;
        var hasInvalidCache = options.CacheCapacity < 0 || options.MaxBatchScripts <= 0 || options.MaxBatchSourceLength <= 0;
        var hasInvalidExecutionLimits = options.MaxLoopIterationsAndLocalFunctionCalls <= 0 || options.MaxLocalFunctionCallDepth <= 0 || options.MaxLocalFunctionCallDepth > CompilerConfiguration.MaximumLocalFunctionCallDepth;
        var isInvalid = hasInvalidLimits || exceedsSupportedDepth || hasInvalidCache || hasInvalidExecutionLimits;
        if (isInvalid)
        {
            throw ScriptFoundryException.InvalidOptions();
        }
    }

    public static void ThrowIfConfigurationIsInvalid(SafeCompilerConfiguration configuration)
    {
        ThrowIfNull(configuration);
        ThrowIfNull(configuration.Types);
        ThrowIfNull(configuration.Methods);
        ThrowIfNull(configuration.Properties);
        ThrowIfNull(configuration.Options);
        ThrowIfNull(configuration.Dependencies);
        ThrowIfNull(configuration.ExtensionMethodClasses);
        ThrowIfOptionsAreInvalid(configuration.Options);
    }

    public static void ThrowIfOptionsAreInvalid(IsolatedScriptOptions options)
    {
        ThrowIfNull(options);

        var isInvalid = string.IsNullOrWhiteSpace(options.DotnetHostPath) || options.MaxSourceLength <= 0;
        if (isInvalid)
        {
            throw ScriptFoundryException.InvalidOptions();
        }

        ScriptFoundryException.ThrowIfWorkerTimeoutIsInvalid(options.Timeout);
    }

    public static void ThrowIfWorkerAssemblyIsMissing(string path)
    {
        if (!File.Exists(path))
        {
            throw ScriptFoundryException.MissingWorker(path);
        }
    }

    public static void ThrowIfWorkerTimeoutIsInvalid(TimeSpan timeout)
    {
        ScriptFoundryException.ThrowIfTimeoutIsNotPositive(timeout);

        if (timeout.TotalMilliseconds > IsolationConfiguration.MaximumTimeoutMilliseconds)
        {
            throw ScriptFoundryException.InvalidTimeout();
        }
    }

    public static void ThrowIfParameterNamesAreNotUnique(ScriptParameter[] parameters)
    {
        ThrowIfNull(parameters);

        var hasDuplicateNames = parameters.Select(parameter => parameter.Name).Distinct().Count() != parameters.Length;
        if (hasDuplicateNames)
        {
            throw ScriptFoundryException.DuplicateParameterNames();
        }
    }
}
