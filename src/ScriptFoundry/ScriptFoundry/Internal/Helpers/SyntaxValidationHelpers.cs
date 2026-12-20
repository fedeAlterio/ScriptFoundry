using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis;

namespace ScriptFoundry;

internal static class SyntaxValidationHelpers
{

    public static BlockSyntax GetScriptBody(this CompilationUnitSyntax root)
    {
        var methods = root.DescendantNodes().OfType<MethodDeclarationSyntax>().ToArray();
        var hasSingleMethod = methods.Length == 1 && methods[0].Body != null;
        var hasSingleNamespace = root.Members.Count == 1 && root.Members[0] is NamespaceDeclarationSyntax;
        if (!hasSingleMethod || !hasSingleNamespace)
        {
            throw ScriptFoundryException.InvalidScriptBody();
        }

        var scriptNamespace = (NamespaceDeclarationSyntax)root.Members[0];
        var hasSingleClass = scriptNamespace.Members.Count == 1 && scriptNamespace.Members[0] is ClassDeclarationSyntax;
        if (!hasSingleClass)
        {
            throw ScriptFoundryException.InvalidScriptBody();
        }

        var scriptClass = (ClassDeclarationSyntax)scriptNamespace.Members[0];

        if (scriptClass.Members.Count != 1)
        {
            throw ScriptFoundryException.InvalidScriptBody();
        }

        return methods[0].Body!;
    }
}
