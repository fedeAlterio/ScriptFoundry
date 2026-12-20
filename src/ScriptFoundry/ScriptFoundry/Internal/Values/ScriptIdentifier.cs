namespace ScriptFoundry;

internal readonly record struct ScriptIdentifier
{
    private readonly string? _value;

    public ScriptIdentifier(string value)
    {
        ScriptCompilationException.ThrowIfIdentifierIsInvalid(value);
        _value = value;
    }

    public string Value => _value ?? string.Empty;

    public string Escaped => GetEscapedValue();

    private string GetEscapedValue()
    {
        ScriptCompilationException.ThrowIfIdentifierIsInvalid(Value);

        return "@" + Value;
    }
}
