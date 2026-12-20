using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ScriptFoundry;

internal static class ExpressionSyntaxHelpers
{
    public static bool IsSingleVariableDeclaration(this LocalDeclarationStatementSyntax declaration)
    {
        return declaration.Modifiers.Count == 0 && declaration.Declaration.Variables.Count == 1;
    }
}
