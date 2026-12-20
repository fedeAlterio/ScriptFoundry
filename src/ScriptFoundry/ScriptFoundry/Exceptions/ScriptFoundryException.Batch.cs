using System.Runtime.Loader;

namespace ScriptFoundry;

public partial class ScriptFoundryException
{
    public static void ThrowIfScriptNameIsInvalid(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw InvalidScriptName();
        }
    }

    internal static void ThrowIfBatchLimitsAreExceeded(int count, long sourceLength, SafeCompilerOptions options)
    {
        var exceedsLimits = count > options.MaxBatchScripts || sourceLength > options.MaxBatchSourceLength;
        if (exceedsLimits)
        {
            throw ScriptCompilationException.Security("Batch size limit exceeded.");
        }
    }

    internal static void ThrowIfBatchIsEmpty(int count)
    {
        if (count == 0)
        {
            throw EmptyBatch();
        }
    }

    internal static void ThrowIfScriptNameIsDuplicate(bool isUnique, string name)
    {
        if (!isUnique)
        {
            throw DuplicateScriptName(name);
        }
    }

    internal static void ThrowIfBatchIsDisposed(LoadedScriptAssembly? context)
    {
        if (context == null)
        {
            throw DisposedScript(nameof(CompiledScriptBatch));
        }
    }

    internal static void ThrowIfBatchFunctionIsMissing(bool found, string name)
    {
        if (!found)
        {
            throw MissingBatchFunction(name);
        }
    }

    internal static void ThrowIfBatchFunctionTypeIsInvalid(string name, Type requested, Type actual)
    {
        if (requested != actual)
        {
            throw InvalidBatchFunctionType(name, requested, actual);
        }
    }

    internal static ScriptCompilationException BatchScriptFailed(string name, ScriptCompilationException exception)
    {
        var items = exception.Diagnostics.Items.Select(item => item with
        {
            Message = $"[{name}] {item.Message}"
        }).ToArray();

        return new ScriptCompilationException(new CompilationDiagnostics(Array.AsReadOnly(items)), exception);
    }

    private static ArgumentException InvalidScriptName()
    {
        return new ArgumentException("A non-empty script name is required.", "name");
    }

    private static ArgumentException EmptyBatch()
    {
        return new ArgumentException("A batch must contain at least one script.", "scripts");
    }

    private static ArgumentException DuplicateScriptName(string name)
    {
        return new ArgumentException($"Duplicate script name: {name}.", "scripts");
    }

    private static KeyNotFoundException MissingBatchFunction(string name)
    {
        return new KeyNotFoundException($"The batch does not contain script '{name}'.");
    }

    private static ArgumentException InvalidBatchFunctionType(string name, Type requested, Type actual)
    {
        return new ArgumentException($"Script '{name}' has delegate type {actual}; requested {requested}.", "name");
    }
}
