using System;
using System.Collections.Generic;
using System.Linq;

namespace ScriptFoundry;

public sealed class ScriptContextSchemaTreeNode
{
    internal ScriptContextSchemaTreeNode(int id)
    {
        Id = id;
    }

    public int Id { get; }

    public IReadOnlyDictionary<string, ScriptContextSchemaTreeNode> Children => MutableChildren;

    internal Dictionary<string, ScriptContextSchemaTreeNode> MutableChildren { get; } = new(StringComparer.Ordinal);

    public ScriptContextVariableDescription? Variable { get; internal set; }

    public ScriptContextHostNodeDescription? HostNode { get; internal set; }

    public bool HasWritableDescendants => Variable?.CanWrite == true || Children.Values.Any(child => child.HasWritableDescendants);

    public bool ContainsIndexedVariable => Variable is { Slot: null } || HostNode != null || Children.Values.Any(child => child.ContainsIndexedVariable);
}
