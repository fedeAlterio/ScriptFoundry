namespace ScriptFoundry;

internal sealed record ScriptSignature(IReadOnlyList<ScriptParameter> Parameters, Type ReturnType, bool IsAsync, string TypeAliasesSource = "", bool FirstParameterMembersAreInScope = false)
{
    public ScriptParameter? ReceiverInScope => FirstParameterMembersAreInScope ? Parameters[0] : null;
}
