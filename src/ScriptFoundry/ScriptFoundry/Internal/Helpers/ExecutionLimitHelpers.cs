namespace ScriptFoundry;

internal static class ExecutionLimitHelpers
{
    public static bool ContainsLoopsOrLocalFunctions(this BlockNode program)
    {
        return ScriptAst
            .NodesInSourceOrder(program)
            .Any(IsALoopOrALocalFunction);
    }

    public static bool CountsStepsOutsideNestedLambdas(this BlockNode body)
    {
        return body
            .NodesOutsideNestedLambdas()
            .Any(IsALoopOrALocalFunction);
    }

    public static bool ContainsALambdaThatCountsSteps(this BlockNode body)
    {
        return ScriptAst
            .NodesInSourceOrder(body)
            .OfType<LambdaNode>()
            .Any(lambda => lambda.Body.CountsStepsOutsideNestedLambdas());
    }

    public static bool CountsStepsInItsOwnBudget(this LambdaNode lambda)
    {
        return lambda.Body.CountsStepsOutsideNestedLambdas() || lambda.Body.ContainsALambdaThatCountsSteps();
    }

    private static IEnumerable<object> NodesOutsideNestedLambdas(this BlockNode body)
    {
        var nodes = ScriptAst.NodesInSourceOrder(body);
        var insideNestedLambdas = nodes
            .OfType<LambdaNode>()
            .SelectMany(lambda => ScriptAst.NodesInSourceOrder(lambda.Body))
            .ToHashSet(ReferenceEqualityComparer.Instance);

        return nodes.Where(node => !insideNestedLambdas.Contains(node));
    }

    private static bool IsALoopOrALocalFunction(object node)
    {
        return node is WhileNode or DoWhileNode or ForNode or LocalFunctionDeclarationNode;
    }
}
