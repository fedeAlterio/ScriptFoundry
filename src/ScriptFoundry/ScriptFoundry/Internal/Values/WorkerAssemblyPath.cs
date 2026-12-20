namespace ScriptFoundry;

internal readonly record struct WorkerAssemblyPath
{
    public WorkerAssemblyPath(string value)
    {
        ScriptFoundryException.ThrowIfNull(value);
        Value = Path.GetFullPath(value);
        ScriptFoundryException.ThrowIfWorkerAssemblyIsMissing(Value);
    }

    public string Value { get; }
}
