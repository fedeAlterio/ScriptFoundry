namespace ScriptFoundry;

internal static class ExecutionLimitHelpers
{
    public static bool CountsSteps(this BlockNode program)
    {
        return ScriptAst
            .NodesInSourceOrder(program)
            .Any(IsANodeThatCountsSteps);
    }

    private static bool IsANodeThatCountsSteps(object node)
    {
        return node is WhileNode or DoWhileNode or ForNode or LocalFunctionDeclarationNode or LambdaNode;
    }
}
