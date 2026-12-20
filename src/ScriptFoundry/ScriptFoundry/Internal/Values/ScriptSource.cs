namespace ScriptFoundry;

internal readonly record struct ScriptSource
{
    private readonly string? _value;

    public ScriptSource(string value)
    {
        ScriptFoundryException.ThrowIfNull(value);
        _value = value;
    }

    public string Value => _value ?? string.Empty;
}
