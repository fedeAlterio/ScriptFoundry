using System.Collections.Generic;

namespace ScriptFoundry;

public sealed record ScriptContextDescription(
    string ContextBaseTypeNameAndInterfaces,
    string ContextSourceTypeName,
    IReadOnlyList<ScriptContextVariableDescription> Variables,
    IReadOnlyList<ScriptContextHostNodeDescription> HostNodes,
    IReadOnlyList<ScriptContextFunctionDescription> Functions,
    ScriptContextRootMembers RootMembers,
    ScriptContextAccessorNames AccessorNames);

public sealed record ScriptContextVariableDescription(string Path, string TypeName, bool CanWrite, int? Slot);

public sealed record ScriptContextHostNodeDescription(
    string Path,
    string HostTypeName,
    IReadOnlyList<ScriptContextHostPropertyDescription> Properties,
    IReadOnlyList<ScriptContextHostMethodDescription> Methods);

public sealed record ScriptContextHostPropertyDescription(string Name, string TypeName);

public sealed record ScriptContextHostMethodDescription(string Name, string ReturnTypeName, IReadOnlyList<string> ParameterTypeNames);

public sealed record ScriptContextFunctionDescription(string Name, IReadOnlyList<ScriptContextFunctionParameterDescription> Parameters, string ReturnTypeName);

public sealed record ScriptContextFunctionParameterDescription(string Name, string TypeName);

public sealed record ScriptContextAccessorNames(string ReadMethodName, string WriteMethodName, string ReadHostNodeMethodName, string CallFunctionMethodName);

public abstract record ScriptContextRootMembers
{
    private protected ScriptContextRootMembers()
    {
    }
}

public sealed record RootMembersStayUnderVariables : ScriptContextRootMembers;

public sealed record RootMembersAreContextMembers(IReadOnlyList<string> NamesKeptOffTheContext, IReadOnlyList<string> MemberNamesOfTheContextBaseType) : ScriptContextRootMembers;
