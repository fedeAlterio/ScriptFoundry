using Microsoft.CodeAnalysis;

namespace ScriptFoundry;

internal static class DiagnosticHelpers
{
    public static ScriptAnalysis PreserveOriginalDiagnostics(this ScriptAnalysis analysis, CompilationDiagnostics? originalDiagnostics)
    {
        if (originalDiagnostics == null)
        {
            return analysis;
        }

        return analysis with
        {
            Diagnostics = originalDiagnostics
        };
    }

    public static string FormatDiagnosticMessages(this CompilationDiagnostics diagnostics)
    {
        return string.Join(Environment.NewLine, diagnostics.Items.Select(diagnostic => $"{diagnostic.Id}: {diagnostic.Message}"));
    }

    public static CompilationDiagnostics ToCompilationDiagnostics(this IEnumerable<Diagnostic> diagnostics, int lineOffset = 0)
    {
        var items = diagnostics.Where(IsWarningOrError).Select(diagnostic => diagnostic.ToScriptDiagnostic(lineOffset)).ToArray();

        return new CompilationDiagnostics(Array.AsReadOnly(items));
    }

    public static ScriptDiagnostic ToScriptDiagnostic(this Diagnostic diagnostic, int lineOffset)
    {
        var location = diagnostic.Location.GetLineSpan().StartLinePosition;
        int? line = diagnostic.Location.IsInSource ? Math.Max(1, location.Line + 1 - lineOffset) : null;
        int? column = diagnostic.Location.IsInSource ? location.Character + 1 : null;

        return new ScriptDiagnostic(diagnostic.Id, diagnostic.GetMessage(), diagnostic.Severity.ToString(), line, column);
    }

    private static bool IsWarningOrError(Diagnostic diagnostic)
    {
        return diagnostic.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning;
    }
}
