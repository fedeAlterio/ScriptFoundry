namespace ScriptFoundry;

public sealed partial class ScriptCompilationException : ScriptFoundryException
{
    public ScriptCompilationException(CompilationDiagnostics diagnostics, Exception? innerException = null) : base(diagnostics.FormatDiagnosticMessages(), innerException)
    {
        Diagnostics = diagnostics;
    }

    public CompilationDiagnostics Diagnostics { get; }

    internal static ScriptCompilationException Security(string message)
    {
        var diagnostic = new ScriptDiagnostic("SAFE001", message, "Error");
        var diagnostics = new CompilationDiagnostics(new[]
        {
            diagnostic
        });

        return new ScriptCompilationException(diagnostics);
    }
}
