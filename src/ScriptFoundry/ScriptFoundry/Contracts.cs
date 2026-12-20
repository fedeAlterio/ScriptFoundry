using System.Runtime.Loader;

namespace ScriptFoundry;

public sealed record ScriptDiagnostic(string Id, string Message, string Severity, int? Line = null, int? Column = null);

public sealed record CompilationDiagnostics(IReadOnlyList<ScriptDiagnostic> Items)
{
    public bool HasErrors => Items.Any(diagnostic => diagnostic.Severity == "Error");
}

public sealed record ScriptParameter(string Name, Type Type);

public sealed record ScriptAnalysis(BlockNode Ast, IReadOnlyList<ScriptParameter> Parameters, Type ReturnType, bool IsAsync, CompilationDiagnostics Diagnostics);

public sealed class CompiledScript<TDelegate> : IDisposable where TDelegate : Delegate
{
    private TDelegate? _function;
    private AssemblyLoadContext? _context;

    internal CompiledScript(TDelegate function, AssemblyLoadContext context, string source, string generatedSource, string id, ScriptAnalysis analysis)
    {
        _function = function;
        _context = context;
        Source = source;
        GeneratedSource = generatedSource;
        ScriptId = id;
        Analysis = analysis;
        LoadContextReference = new WeakReference(context);
    }

    public TDelegate Function => _function ?? throw ScriptFoundryException.DisposedScript(nameof(CompiledScript<TDelegate>));

    public string Source { get; }

    public string GeneratedSource { get; }

    public string ScriptId { get; }

    public ScriptAnalysis Analysis { get; }

    public CompilationDiagnostics Diagnostics => Analysis.Diagnostics;

    public WeakReference LoadContextReference { get; }

    public void Dispose()
    {
        _function = null;
        Interlocked.Exchange(ref _context, null)?.Unload();
    }
}
