using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace ScriptFoundry;

public static class ScriptContextSourceWriter
{
    private const string FunctionsTypeName = "ContextFunctions";
    private const string FunctionsMemberName = "Functions";

    public static string WriteContextSource(ScriptContextDescription description, string namespaceName)
    {
        var root = BuildSchemaTree(description);
        return WriteContextSource(description, root, namespaceName);
    }

    public static ScriptContextSchemaTreeNode BuildSchemaTree(ScriptContextDescription description)
    {
        var root = new ScriptContextSchemaTreeNode(0);
        var nextId = 1;
        foreach (var variable in description.Variables)
        {
            var node = FindOrAddSchemaNode(root, variable.Path, ref nextId);
            var hasConflict = node.Children.Count != 0 || node.Variable != null || node.HostNode != null;
            if (hasConflict)
            {
                throw ScriptContextSchemaConflictException.ForPath(variable.Path);
            }

            node.Variable = variable;
        }

        foreach (var hostNode in description.HostNodes)
        {
            var node = FindOrAddSchemaNode(root, hostNode.Path, ref nextId);
            var hasConflict = node.Variable != null || node.HostNode != null;
            if (hasConflict)
            {
                throw ScriptContextSchemaConflictException.ForPath(hostNode.Path);
            }

            node.HostNode = hostNode;
        }

        return root;
    }

    public static string WriteContextSource(ScriptContextDescription description, ScriptContextSchemaTreeNode root, string namespaceName)
    {
        var source = new StringBuilder();
        var sourceType = description.ContextSourceTypeName;
        source.Append("namespace ").Append(namespaceName).Append(" { public class Context : ").Append(description.ContextBaseTypeNameAndInterfaces);
        source.Append(" { public Context(").Append(sourceType).Append(" source) : base(source) { Variables = new Node0(this, string.Empty); }");
        source.Append(" protected Context() : base((").Append(sourceType).Append(")null) { Variables = default; }");
        source.Append(" public Node0 Variables { get; }");
        if (description.RootMembers is RootMembersAreContextMembers rootMembers)
        {
            AppendRootMembersOfContext(source, root, rootMembers);
        }

        if (description.Functions.Count != 0)
        {
            source.Append(" public ").Append(FunctionsTypeName).Append(' ').Append(FunctionsMemberName).Append(" => new ").Append(FunctionsTypeName).Append("(this);");
        }

        source.Append(" }");
        AppendFunctions(source, description);
        AppendNode(source, root, description);
        source.Append('}');
        return source.ToString();
    }

    public static bool IsAvailableAsContextMember(string name, RootMembersAreContextMembers rootMembers)
    {
        var isGeneratedMember = name == "*" || name == "Context" || name == "Variables" || name == FunctionsMemberName;
        return !isGeneratedMember && !rootMembers.NamesKeptOffTheContext.Contains(name) && !rootMembers.MemberNamesOfTheContextBaseType.Contains(name);
    }

    internal static string Escaped(string identifier)
    {
        return "@" + identifier;
    }

    private static ScriptContextSchemaTreeNode FindOrAddSchemaNode(ScriptContextSchemaTreeNode root, string path, ref int nextId)
    {
        var current = root;
        foreach (var segment in path.Split('.'))
        {
            if (current.Variable != null)
            {
                throw ScriptContextSchemaConflictException.ForPath(path);
            }

            if (!current.MutableChildren.TryGetValue(segment, out var child))
            {
                child = new ScriptContextSchemaTreeNode(nextId++);
                current.MutableChildren.Add(segment, child);
            }

            current = child;
        }

        return current;
    }

    private static void AppendRootMembersOfContext(StringBuilder source, ScriptContextSchemaTreeNode root, RootMembersAreContextMembers rootMembers)
    {
        foreach (var entry in root.Children.Where(entry => IsAvailableAsContextMember(entry.Key, rootMembers)))
        {
            var escaped = Escaped(entry.Key);
            if (entry.Value.Variable is { } variable)
            {
                source.Append(" public ").Append(variable.TypeName).Append(' ').Append(escaped)
                    .Append(" { get { return Variables.").Append(escaped).Append("; }");
                if (variable.CanWrite)
                {
                    source.Append(" set { Variables.").Append(escaped).Append(" = value; }");
                }

                source.Append(" }");
            }
            else
            {
                source.Append(" public Node").Append(entry.Value.Id).Append(' ').Append(escaped).Append(" => Variables.").Append(escaped).Append(';');
            }
        }
    }

    private static void AppendFunctions(StringBuilder source, ScriptContextDescription description)
    {
        if (description.Functions.Count == 0)
        {
            return;
        }

        var baseType = description.ContextSourceTypeName;
        var call = Escaped(description.AccessorNames.CallFunctionMethodName);
        source.Append("public readonly struct ").Append(FunctionsTypeName).Append(" { private readonly ").Append(baseType).Append(" _context; public ")
            .Append(FunctionsTypeName).Append('(').Append(baseType).Append(" context) { _context = context; }");
        foreach (var function in description.Functions)
        {
            var parameters = function.Parameters.Select(parameter => parameter.TypeName + " " + Escaped(parameter.Name));
            var arguments = function.Parameters.Count == 0
                ? "System.Array.Empty<object>()"
                : "new object[] { " + string.Join(", ", function.Parameters.Select(parameter => Escaped(parameter.Name))) + " }";
            source.Append(" public ").Append(function.ReturnTypeName).Append(' ').Append(Escaped(function.Name))
                .Append('(').Append(string.Join(", ", parameters)).Append(") { return this._context.").Append(call).Append('<').Append(function.ReturnTypeName).Append(">(")
                .Append(ScriptLiteralHelpers.ToStringLiteral(function.Name)).Append(", ").Append(arguments).Append("); }");
        }

        source.Append(" }");
    }

    private static void AppendHostMembers(StringBuilder source, ScriptContextSchemaTreeNode node, ScriptContextDescription description)
    {
        if (node.HostNode is not { } hostNode)
        {
            return;
        }

        var host = "_context." + Escaped(description.AccessorNames.ReadHostNodeMethodName) + "<" + hostNode.HostTypeName + ">(_prefix.Substring(0, _prefix.Length - 1))";
        foreach (var property in hostNode.Properties.Where(property => !node.Children.ContainsKey(property.Name)))
        {
            source.Append("public ").Append(property.TypeName).Append(' ').Append(Escaped(property.Name))
                .Append(" => ").Append(host).Append('.').Append(Escaped(property.Name)).Append(';');
        }

        foreach (var method in hostNode.Methods.Where(method => !node.Children.ContainsKey(method.Name)))
        {
            var declaration = string.Join(", ", method.ParameterTypeNames.Select((typeName, index) => typeName + " argument" + index));
            var arguments = string.Join(", ", method.ParameterTypeNames.Select((_, index) => "argument" + index));
            var call = host + "." + Escaped(method.Name) + "(" + arguments + ")";
            source.Append("public ").Append(method.ReturnTypeName).Append(' ').Append(Escaped(method.Name))
                .Append('(').Append(declaration).Append(')')
                .Append(method.ReturnTypeName == "void" ? " { " + call + "; }" : " => " + call + ";");
        }
    }

    private static void AppendNode(StringBuilder source, ScriptContextSchemaTreeNode node, ScriptContextDescription description)
    {
        var contextSourceType = description.ContextSourceTypeName;
        source.Append(node.HasWritableDescendants ? "public sealed class Node" : "public readonly struct Node").Append(node.Id).Append(" { private readonly ")
            .Append(contextSourceType).Append(" _context; private readonly string _prefix;");

        foreach (var child in node.Children.Values)
        {
            var needsChildField = child.Variable == null && child.HasWritableDescendants && !node.Children.ContainsKey("*");
            if (needsChildField)
            {
                source.Append("private readonly Node").Append(child.Id).Append(" _child").Append(child.Id).Append(';');
            }
        }

        source.Append("public Node").Append(node.Id).Append('(').Append(contextSourceType)
            .Append(" context, string prefix) { _context = context; _prefix = prefix;");

        foreach (var entry in node.Children)
        {
            var initializesChildField = entry.Key != "*" && entry.Value.Variable == null && entry.Value.HasWritableDescendants;
            if (initializesChildField)
            {
                source.Append("_child").Append(entry.Value.Id).Append(" = new Node").Append(entry.Value.Id).Append("(context, prefix + ")
                    .Append(ScriptLiteralHelpers.ToStringLiteral(entry.Key + ".")).Append(");");
            }
        }

        source.Append('}');
        AppendHostMembers(source, node, description);

        foreach (var entry in node.Children)
        {
            AppendChildMember(source, entry.Key, entry.Value, description);
        }

        source.Append('}');
        foreach (var child in node.Children.Values)
        {
            if (child.Variable == null)
            {
                AppendNode(source, child, description);
            }
        }
    }

    private static void AppendChildMember(StringBuilder source, string name, ScriptContextSchemaTreeNode child, ScriptContextDescription description)
    {
        var path = name == "*" ? "_prefix + id + \".\"" : "_prefix + " + ScriptLiteralHelpers.ToStringLiteral(name + ".");
        if (name == "*")
        {
            source.Append("public Node").Append(child.Id).Append(" this[string id] => new Node").Append(child.Id).Append("(_context, ").Append(path).Append(");");
        }
        else if (child.Variable is { } variable)
        {
            AppendVariableMember(source, name, variable, description);
        }
        else if (child.HasWritableDescendants)
        {
            source.Append("public Node").Append(child.Id).Append(' ').Append(Escaped(name))
                .Append(" => _child").Append(child.Id).Append(';');
        }
        else
        {
            var needsPrefix = child.ContainsIndexedVariable;
            source.Append("public Node").Append(child.Id).Append(' ').Append(Escaped(name))
                .Append(" => new Node").Append(child.Id).Append("(_context, ").Append(needsPrefix ? path : "string.Empty").Append(");");
        }
    }

    private static void AppendVariableMember(StringBuilder source, string name, ScriptContextVariableDescription variable, ScriptContextDescription description)
    {
        var typeName = variable.TypeName;
        var variablePath = variable.Slot is { } slot
            ? slot.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : "_prefix + " + ScriptLiteralHelpers.ToStringLiteral(name);
        source.Append("public ").Append(typeName).Append(' ').Append(Escaped(name))
            .Append(" { get { return _context.").Append(Escaped(description.AccessorNames.ReadMethodName))
            .Append('<').Append(typeName).Append(">(").Append(variablePath).Append("); }");

        if (variable.CanWrite)
        {
            source.Append("set { _context.").Append(Escaped(description.AccessorNames.WriteMethodName))
                .Append('<').Append(typeName).Append(">(").Append(variablePath).Append(", value); }");
        }

        source.Append('}');
    }
}
