namespace ScriptFoundry;

internal sealed record ContextSchemaCompilationData(
    IReadOnlyDictionary<GeneratedPropertyName, ScriptVariableDefinition> VariablesByProperty,
    IReadOnlyDictionary<string, string> PathsByNodeTypeName,
    IReadOnlyList<Type> Types,
    byte[] AssemblyImage);

internal readonly record struct GeneratedPropertyName(string DeclaringTypeName, string PropertyName);
