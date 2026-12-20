using System.Text;

namespace ScriptFoundry;

internal static class TypeAliasHelpers
{
    public static string BuildTypeAliasSource(this IReadOnlyDictionary<string, Type> aliases)
    {
        ScriptFoundryException.ThrowIfNull(aliases);
        if (aliases.Count == 0)
        {
            return string.Empty;
        }

        var source = new StringBuilder();
        foreach (var (name, type) in aliases)
        {
            ScriptFoundryException.ThrowIfNull(type);
            source.Append("using ");
            source.Append(new ScriptIdentifier(name).Escaped);
            source.Append(" = ");
            source.Append(type.ToScriptTypeName());
            source.Append("; ");
        }

        return source.ToString();
    }
}
