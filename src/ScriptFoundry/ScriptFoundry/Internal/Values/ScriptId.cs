namespace ScriptFoundry;

internal readonly record struct ScriptId
{
    private readonly string? _value;

    public ScriptId(string value)
    {
        ScriptFoundryException.ThrowIfNull(value);
        _value = value;
    }

    public string Value => _value ?? string.Empty;
}
