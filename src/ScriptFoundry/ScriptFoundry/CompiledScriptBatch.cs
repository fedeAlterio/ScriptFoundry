using System.Collections.ObjectModel;

namespace ScriptFoundry;

public sealed class CompiledScriptBatch : IDisposable
{
    private readonly Dictionary<string, Delegate> _functions;
    private readonly object _lock = new();
    private LoadedScriptAssembly? _context;
    private BatchCompilationMetadata? _metadata;

    internal CompiledScriptBatch(LoadedScriptAssembly context, Dictionary<string, Delegate> functions, BatchCompilationMetadata metadata)
    {
        _context = context;
        _functions = functions;
        _metadata = metadata;
        BatchId = metadata.Id.Value;
        LoadContextReference = new WeakReference(context.Context);
    }

    public string BatchId { get; }

    public string GeneratedSource => CompilationMetadata.GeneratedSource.Value;

    public IReadOnlyDictionary<string, ScriptAnalysis> Analyses => CompilationMetadata.Analyses;

    internal PackagedBatch Package => CompilationMetadata.Package;

    public WeakReference LoadContextReference { get; }

    public IReadOnlyDictionary<string, Delegate> Functions => GetFunctionSnapshot();

    public TDelegate GetFunction<TDelegate>(string name) where TDelegate : Delegate
    {
        ScriptFoundryException.ThrowIfNull(name);

        lock (_lock)
        {
            ScriptFoundryException.ThrowIfBatchIsDisposed(_context);
            var found = _functions.TryGetValue(name, out var function);
            ScriptFoundryException.ThrowIfBatchFunctionIsMissing(found, name);
            ScriptFoundryException.ThrowIfBatchFunctionTypeIsInvalid(name, typeof(TDelegate), function!.GetType());

            return (TDelegate)function;
        }
    }

    public void DiscardCompilationData()
    {
        _metadata = null;
    }

    public void Dispose()
    {
        LoadedScriptAssembly? context;
        lock (_lock)
        {
            context = _context;
            _context = null;
            _functions.Clear();
        }

        context?.Release();
    }

    private BatchCompilationMetadata CompilationMetadata => _metadata ?? throw ScriptFoundryException.CompilationDataDiscarded(nameof(CompiledScriptBatch));

    private IReadOnlyDictionary<string, Delegate> GetFunctionSnapshot()
    {
        lock (_lock)
        {
            ScriptFoundryException.ThrowIfBatchIsDisposed(_context);

            return new ReadOnlyDictionary<string, Delegate>(new Dictionary<string, Delegate>(_functions, StringComparer.Ordinal));
        }
    }
}
