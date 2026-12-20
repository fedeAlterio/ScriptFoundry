namespace ScriptFoundry;

public sealed class ScriptDefinition
{
    public string Name { get; }

    public string Source { get; }

    public Type DelegateType { get; }

    public IReadOnlyList<string> ParameterNames { get; }

    public bool FirstParameterMembersAreInScope { get; }

    public static ScriptDefinition Create<TDelegate>(string name, string source, params string[] parameterNames) where TDelegate : Delegate
    {
        return Create(name, source, typeof(TDelegate), parameterNames);
    }

    public static ScriptDefinition Create(string name, string source, Type delegateType, params string[] parameterNames)
    {
        ScriptFoundryException.ThrowIfScriptNameIsInvalid(name);
        ScriptFoundryException.ThrowIfNull(source);
        ScriptFoundryException.ThrowIfNull(parameterNames);
        ScriptFoundryException.ThrowIfDelegateIsNotFunc(delegateType);
        return new ScriptDefinition(name, source, delegateType, parameterNames, false);
    }

    public ScriptDefinition WithFirstParameterMembersInScope()
    {
        return new ScriptDefinition(Name, Source, DelegateType, ParameterNames.ToArray(), true);
    }

    private ScriptDefinition(string name, string source, Type delegateType, string[] parameterNames, bool firstParameterMembersAreInScope)
    {
        Name = name;
        Source = source;
        DelegateType = delegateType;
        ParameterNames = Array.AsReadOnly(parameterNames.ToArray());
        FirstParameterMembersAreInScope = firstParameterMembersAreInScope;
    }
}
