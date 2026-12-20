using System.Reflection;

namespace ScriptFoundry;

public abstract record StatementNode;

public sealed record BlockNode(IReadOnlyList<StatementNode> Statements) : StatementNode;

public sealed record VariableDeclarationNode(string Name, Type Type, ExpressionNode? Initializer) : StatementNode;

public sealed record AssignmentNode(ExpressionNode Target, ExpressionNode Value, AssignmentOperator Operator = AssignmentOperator.Assign) : StatementNode;

public sealed record IfNode(ExpressionNode Condition, StatementNode Then, StatementNode? Else) : StatementNode;

public sealed record ReturnNode(ExpressionNode? Value) : StatementNode;

public sealed record ExpressionStatementNode(ExpressionNode Expression) : StatementNode;

public sealed record LocalFunctionDeclarationNode(string Name, IReadOnlyList<ScriptParameter> Parameters, Type ReturnType, BlockNode Body) : StatementNode
{
    public bool IsAsync { get; init; }
}

public sealed record WhileNode(ExpressionNode Condition, StatementNode Body) : StatementNode;

public sealed record DoWhileNode(StatementNode Body, ExpressionNode Condition) : StatementNode;

public sealed record ForNode(VariableDeclarationNode? Initializer, ExpressionNode? Condition, IReadOnlyList<StatementNode> Iterators, StatementNode Body) : StatementNode;

public sealed record BreakNode : StatementNode;

public sealed record ContinueNode : StatementNode;

public sealed record SwitchStatementNode(ExpressionNode Value, IReadOnlyList<SwitchSectionNode> Sections) : StatementNode;

public sealed record SwitchSectionNode(IReadOnlyList<SwitchLabelNode> Labels, IReadOnlyList<StatementNode> Statements);

public abstract record SwitchLabelNode;

public sealed record CasePatternLabelNode(PatternNode Pattern, ExpressionNode? Guard) : SwitchLabelNode;

public sealed record DefaultLabelNode : SwitchLabelNode;

public abstract record ExpressionNode;

public sealed record ConstantNode(object? Value, Type Type) : ExpressionNode;

public sealed record VariableReferenceNode(string Name, Type Type) : ExpressionNode;

public sealed record BinaryNode(ExpressionNode Left, BinaryOperator Operator, ExpressionNode Right, Type Type) : ExpressionNode;

public sealed record UnaryNode(UnaryOperator Operator, ExpressionNode Operand, Type Type) : ExpressionNode;

public sealed record LocalFunctionCallNode(string Name, IReadOnlyList<ExpressionNode> Arguments, Type ReturnType) : ExpressionNode;

public sealed record MethodCallNode(ExpressionNode? Target, MethodInfo Method, IReadOnlyList<ExpressionNode> Arguments, Type ReturnType) : ExpressionNode;

public sealed record ConstructorCallNode(ConstructorInfo Constructor, IReadOnlyList<ExpressionNode> Arguments, Type Type) : ExpressionNode
{
    public IReadOnlyList<PropertyInitializerNode> Initializers { get; init; } = [];
}

public sealed record PropertyInitializerNode(PropertyInfo Property, ExpressionNode Value);

public sealed record CollectionNode(IReadOnlyList<ExpressionNode> Elements, Type Type) : ExpressionNode;

public sealed record PropertyAccessNode(ExpressionNode? Target, PropertyInfo Property) : ExpressionNode;

public sealed record IndexerAccessNode(ExpressionNode Target, PropertyInfo Property, IReadOnlyList<ExpressionNode> Arguments) : ExpressionNode;

public sealed record LambdaNode(IReadOnlyList<ScriptParameter> Parameters, BlockNode Body, Type Type) : ExpressionNode
{
    public bool IsAsync { get; init; }
}

public sealed record AwaitNode(ExpressionNode Expression, Type ResultType) : ExpressionNode;

public sealed record ConditionalNode(ExpressionNode Condition, ExpressionNode WhenTrue, ExpressionNode WhenFalse, Type Type) : ExpressionNode;

public sealed record ConversionNode(ExpressionNode Expression, Type Type) : ExpressionNode;

public sealed record IsPatternNode(ExpressionNode Value, PatternNode Pattern) : ExpressionNode;

public sealed record SwitchExpressionNode(ExpressionNode Value, IReadOnlyList<SwitchExpressionArmNode> Arms, Type Type) : ExpressionNode;

public sealed record SwitchExpressionArmNode(PatternNode Pattern, ExpressionNode? Guard, ExpressionNode Value);

public abstract record PatternNode;

public sealed record ConstantPatternNode(ExpressionNode Value) : PatternNode;

public sealed record RelationalPatternNode(RelationalPatternOperator Operator, ExpressionNode Value) : PatternNode;

public sealed record TypePatternNode(Type Type) : PatternNode;

public sealed record DeclarationPatternNode(Type Type, string Name) : PatternNode;

public sealed record VarPatternNode(string Name, Type Type) : PatternNode;

public sealed record DiscardPatternNode : PatternNode;

public sealed record NotPatternNode(PatternNode Pattern) : PatternNode;

public sealed record BinaryPatternNode(PatternNode Left, PatternCombinator Combinator, PatternNode Right) : PatternNode;

public sealed record PropertyPatternNode(Type Type, IReadOnlyList<PropertySubpatternNode> Properties) : PatternNode;

public sealed record PropertySubpatternNode(PropertyInfo Property, PatternNode Pattern);

public static class ScriptAst
{
    public static IReadOnlyList<object> NodesInSourceOrder(StatementNode root)
    {
        var nodes = new List<object>();
        var pending = new Stack<object>();
        pending.Push(root);
        while (pending.TryPop(out var node))
        {
            nodes.Add(node);
            PushChildrenInReverseSourceOrder(pending, node);
        }

        return nodes;
    }

    private static void PushChildrenInReverseSourceOrder(Stack<object> pending, object node)
    {
        switch (node)
        {
            case BlockNode block:
                PushInReverse(pending, block.Statements);
                break;
            case VariableDeclarationNode { Initializer: { } initializer }:
                pending.Push(initializer);
                break;
            case AssignmentNode assignment:
                pending.Push(assignment.Value);
                pending.Push(assignment.Target);
                break;
            case IfNode branch:
                PushIfPresent(pending, branch.Else);
                pending.Push(branch.Then);
                pending.Push(branch.Condition);
                break;
            case ReturnNode { Value: { } value }:
                pending.Push(value);
                break;
            case ExpressionStatementNode statement:
                pending.Push(statement.Expression);
                break;
            case LocalFunctionDeclarationNode function:
                pending.Push(function.Body);
                break;
            case WhileNode loop:
                pending.Push(loop.Body);
                pending.Push(loop.Condition);
                break;
            case DoWhileNode loop:
                pending.Push(loop.Condition);
                pending.Push(loop.Body);
                break;
            case ForNode loop:
                pending.Push(loop.Body);
                PushInReverse(pending, loop.Iterators);
                PushIfPresent(pending, loop.Condition);
                PushIfPresent(pending, loop.Initializer);
                break;
            case LocalFunctionCallNode call:
                PushInReverse(pending, call.Arguments);
                break;
            case BinaryNode binary:
                pending.Push(binary.Right);
                pending.Push(binary.Left);
                break;
            case UnaryNode unary:
                pending.Push(unary.Operand);
                break;
            case MethodCallNode call:
                PushInReverse(pending, call.Arguments);
                PushIfPresent(pending, call.Target);
                break;
            case ConstructorCallNode constructor:
                PushInReverse(pending, constructor.Initializers);
                PushInReverse(pending, constructor.Arguments);
                break;
            case PropertyInitializerNode initializer:
                pending.Push(initializer.Value);
                break;
            case CollectionNode collection:
                PushInReverse(pending, collection.Elements);
                break;
            case PropertyAccessNode access:
                PushIfPresent(pending, access.Target);
                break;
            case IndexerAccessNode indexer:
                PushInReverse(pending, indexer.Arguments);
                pending.Push(indexer.Target);
                break;
            case LambdaNode lambda:
                pending.Push(lambda.Body);
                break;
            case AwaitNode awaited:
                pending.Push(awaited.Expression);
                break;
            case ConditionalNode conditional:
                pending.Push(conditional.WhenFalse);
                pending.Push(conditional.WhenTrue);
                pending.Push(conditional.Condition);
                break;
            case ConversionNode conversion:
                pending.Push(conversion.Expression);
                break;
            case SwitchStatementNode switchStatement:
                PushInReverse(pending, switchStatement.Sections);
                pending.Push(switchStatement.Value);
                break;
            case SwitchSectionNode section:
                PushInReverse(pending, section.Statements);
                PushInReverse(pending, section.Labels);
                break;
            case CasePatternLabelNode label:
                PushIfPresent(pending, label.Guard);
                pending.Push(label.Pattern);
                break;
            case IsPatternNode isPattern:
                pending.Push(isPattern.Pattern);
                pending.Push(isPattern.Value);
                break;
            case SwitchExpressionNode switchExpression:
                PushInReverse(pending, switchExpression.Arms);
                pending.Push(switchExpression.Value);
                break;
            case SwitchExpressionArmNode arm:
                pending.Push(arm.Value);
                PushIfPresent(pending, arm.Guard);
                pending.Push(arm.Pattern);
                break;
            case ConstantPatternNode constantPattern:
                pending.Push(constantPattern.Value);
                break;
            case RelationalPatternNode relationalPattern:
                pending.Push(relationalPattern.Value);
                break;
            case NotPatternNode notPattern:
                pending.Push(notPattern.Pattern);
                break;
            case BinaryPatternNode binaryPattern:
                pending.Push(binaryPattern.Right);
                pending.Push(binaryPattern.Left);
                break;
            case PropertyPatternNode propertyPattern:
                PushInReverse(pending, propertyPattern.Properties);
                break;
            case PropertySubpatternNode subpattern:
                pending.Push(subpattern.Pattern);
                break;
        }
    }

    private static void PushInReverse<TNode>(Stack<object> pending, IReadOnlyList<TNode> nodes) where TNode : notnull
    {
        for (var index = nodes.Count - 1; index >= 0; index--)
        {
            pending.Push(nodes[index]);
        }
    }

    private static void PushIfPresent(Stack<object> pending, object? node)
    {
        if (node != null)
        {
            pending.Push(node);
        }
    }
}

public enum AssignmentOperator
{
    Assign,
    Add,
    Subtract,
    Multiply,
    Divide,
    Modulo
}

public enum BinaryOperator
{
    Add,
    Subtract,
    Multiply,
    Divide,
    Modulo,
    Equal,
    NotEqual,
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual,
    And,
    Or,
    BitAnd,
    BitOr,
    Xor,
    LeftShift,
    RightShift,
    Coalesce
}

public enum RelationalPatternOperator
{
    Less,
    LessOrEqual,
    Greater,
    GreaterOrEqual
}

public enum PatternCombinator
{
    And,
    Or
}

public enum UnaryOperator
{
    Plus,
    Minus,
    Not,
    BitNot,
    PreIncrement,
    PreDecrement,
    PostIncrement,
    PostDecrement
}
