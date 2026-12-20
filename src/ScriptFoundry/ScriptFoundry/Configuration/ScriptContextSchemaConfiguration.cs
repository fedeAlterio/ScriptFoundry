namespace ScriptFoundry;

public sealed record ScriptVariableDefinition(string Path, Type Type, bool CanWrite = false)
{
    public int? Slot { get; init; }
}

public sealed record ScriptHostNodeDefinition(string Path, Type HostType);

public sealed record ScriptContextFunctionDefinition(string Name, IReadOnlyList<ScriptParameter> Parameters, Type ReturnType);

public sealed record ScriptContextSchemaConfiguration
{
    public required Type ContextBaseType { get; init; }

    public IReadOnlyList<ScriptVariableDefinition> Variables { get; init; } = [];

    public IReadOnlyList<ScriptHostNodeDefinition> HostNodes { get; init; } = [];

    public bool RootMembersAreContextMembers { get; init; }

    public IReadOnlyList<string> NamesKeptOffTheContext { get; init; } = [];

    public IReadOnlyList<ScriptContextFunctionDefinition> Functions { get; init; } = [];

    public string ReadMethodName { get; init; } = "ReadVariable";

    public string WriteMethodName { get; init; } = "WriteVariable";

    public string ReadHostNodeMethodName { get; init; } = "ReadHostNode";

    public string CallFunctionMethodName { get; init; } = "CallFunction";
}
