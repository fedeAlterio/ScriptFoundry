namespace ScriptFoundry;

internal readonly record struct WorkerMessage
{
    private readonly string? _value;

    public WorkerMessage(string value)
    {
        ScriptFoundryException.ThrowIfNull(value);
        _value = value;
    }

    public string Value => _value ?? string.Empty;
}
