namespace ScriptFoundry;

internal static class ExpressionTypeHelpers
{
    public static Type GetExpressionType(this ExpressionNode expression)
    {
        return expression switch
        {
            ConstantNode constant => constant.Type,
            VariableReferenceNode variable => variable.Type,
            BinaryNode binary => binary.Type,
            UnaryNode unary => unary.Type,
            MethodCallNode call => call.ReturnType,
            LocalFunctionCallNode call => call.ReturnType,
            ConstructorCallNode constructor => constructor.Type,
            PropertyAccessNode property => property.Property.PropertyType,
            IndexerAccessNode indexer => indexer.Property.PropertyType,
            LambdaNode lambda => lambda.Type,
            AwaitNode awaited => awaited.ResultType,
            ConditionalNode conditional => conditional.Type,
            ConversionNode conversion => conversion.Type,
            IsPatternNode => typeof(bool),
            SwitchExpressionNode switchExpression => switchExpression.Type,
            _ => throw ScriptFoundryException.UnknownExpression()
        };
    }
}
