using System.Text.Json;

namespace ScriptFoundry;

public sealed record IsolatedScriptRequest(string Source, string InputType, string ResultType, JsonElement Input, bool IsAsync);

public sealed record IsolatedScriptResponse(JsonElement Result, CompilationDiagnostics? Diagnostics = null, string? Error = null);

/// <summary>Fixed protocol; requests cannot name arbitrary CLR types or host capabilities.</summary>
public static class IsolatedScriptProtocol
{
    public const int MaxMessageLength = IsolationConfiguration.MaxMessageLength;

    public static string TypeCode(Type type)
    {
        return IsolationConfiguration.ScalarTypes.FirstOrDefault(pair => pair.Value == type).Key ?? throw ScriptFoundryException.UnsupportedScalarType();
    }

    public static Type ResolveType(string code)
    {
        var isSupported = IsolationConfiguration.ScalarTypes.TryGetValue(code, out var type);
        if (!isSupported)
        {
            throw ScriptFoundryException.UnsupportedTypeCode();
        }

        return type!;
    }

    public static Task<string> ReadBoundedAsync(TextReader reader, CancellationToken cancellationToken)
    {
        return reader.ReadBoundedMessageAsync(cancellationToken);
    }
}
