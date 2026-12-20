using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace ScriptFoundry;

internal sealed partial class ScriptSemanticAnalyzer
{
    private readonly SemanticModel _model;
    private readonly SymbolResolver _resolver;
    private readonly ITypeRegistry _types;
    private readonly OperationValidator _validator;
    private readonly ScriptParameter? _receiverInScope;

    public ScriptSemanticAnalyzer(SemanticModel model, SymbolResolver resolver, ITypeRegistry types, IMethodRegistry methods, IPropertyRegistry properties, ScriptParameter? receiverInScope)
    {
        _model = model;
        _resolver = resolver;
        _types = types;
        _receiverInScope = receiverInScope;
        _validator = new OperationValidator(resolver, types, methods, properties, receiverInScope?.Type);
    }

    public void ValidateOperations(IOperation operation)
    {
        _validator.ValidateOperationTree(operation);
    }

    public BlockNode BuildBlock(BlockSyntax block)
    {
        var statements = block.Statements.Select(BuildStatement).ToArray();

        return new BlockNode(Array.AsReadOnly(statements));
    }

    private Type ResolveExpressionType(ExpressionSyntax expression)
    {
        var typeInfo = _model.GetTypeInfo(expression);
        var type = typeInfo.Type ?? typeInfo.ConvertedType;

        return type == null ? typeof(object) : _resolver.ResolveAllowedType(type, _types);
    }

    private StatementNode BuildStatement(StatementSyntax statement)
    {
        return statement switch
        {
            BlockSyntax block => BuildBlock(block),
            LocalDeclarationStatementSyntax declaration when declaration.IsSingleVariableDeclaration() => BuildVariable(declaration.Declaration.Variables[0]),
            IfStatementSyntax conditional => BuildConditionalStatement(conditional),
            ReturnStatementSyntax result => new ReturnNode(result.Expression == null ? null : BuildExpression(result.Expression)),
            ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax assignment } => BuildAssignment(assignment),
            ExpressionStatementSyntax expression => new ExpressionStatementNode(BuildExpression(expression.Expression)),
            LocalFunctionStatementSyntax function => BuildLocalFunction(function),
            WhileStatementSyntax loop => new WhileNode(BuildExpression(loop.Condition), BuildStatement(loop.Statement)),
            DoStatementSyntax loop => new DoWhileNode(BuildStatement(loop.Statement), BuildExpression(loop.Condition)),
            ForStatementSyntax loop => BuildForLoop(loop),
            BreakStatementSyntax => new BreakNode(),
            ContinueStatementSyntax => new ContinueNode(),
            SwitchStatementSyntax switchStatement => BuildSwitchStatement(switchStatement),
            _ => throw ScriptFoundryException.UnsupportedStatement(statement.Kind())
        };
    }

    private LocalFunctionDeclarationNode BuildLocalFunction(LocalFunctionStatementSyntax function)
    {
        var symbol = (IMethodSymbol)_model.GetDeclaredSymbol(function)!;
        ScriptCompilationException.ThrowIfLocalFunctionIsUnsupported(function, symbol);
        var parameters = symbol.Parameters
            .Select(parameter => new ScriptParameter(parameter.Name, _resolver.ResolveAllowedType(parameter.Type, _types)))
            .ToArray();
        var returnType = _resolver.ResolveAllowedType(symbol.ReturnType, _types);
        var producesNoValue = symbol.ReturnsVoid || symbol.ReturnsAValuelessAwaitable();
        var body = function.Body is { } block ? BuildBlock(block) : BuildExpressionBody(function.ExpressionBody!.Expression, producesNoValue);

        return new LocalFunctionDeclarationNode(function.Identifier.ValueText, Array.AsReadOnly(parameters), returnType, body)
        {
            IsAsync = symbol.IsAsync
        };
    }

    private BlockNode BuildExpressionBody(ExpressionSyntax expression, bool producesNoValue)
    {
        var value = BuildExpression(expression);
        StatementNode statement = producesNoValue ? new ExpressionStatementNode(value) : new ReturnNode(value);

        return new BlockNode(Array.AsReadOnly(new[]
        {
            statement
        }));
    }

    private ForNode BuildForLoop(ForStatementSyntax loop)
    {
        ScriptCompilationException.ThrowIfForLoopIsUnsupported(loop);
        var initializer = loop.Declaration == null ? null : BuildVariable(loop.Declaration.Variables[0]);
        var condition = loop.Condition == null ? null : BuildExpression(loop.Condition);
        var iterators = loop.Incrementors
            .Select(BuildIterator)
            .ToArray();

        return new ForNode(initializer, condition, Array.AsReadOnly(iterators), BuildStatement(loop.Statement));
    }

    private StatementNode BuildIterator(ExpressionSyntax iterator)
    {
        return iterator is AssignmentExpressionSyntax assignment
            ? BuildAssignment(assignment)
            : new ExpressionStatementNode(BuildExpression(iterator));
    }

    private VariableDeclarationNode BuildVariable(VariableDeclaratorSyntax variable)
    {
        var symbol = (ILocalSymbol)_model.GetDeclaredSymbol(variable)!;
        var type = _resolver.ResolveAllowedType(symbol.Type, _types);
        var initializer = variable.Initializer == null ? null : BuildExpression(variable.Initializer.Value);

        return new VariableDeclarationNode(variable.Identifier.ValueText, type, initializer);
    }

    private IfNode BuildConditionalStatement(IfStatementSyntax conditional)
    {
        var condition = BuildExpression(conditional.Condition);
        var thenBranch = BuildStatement(conditional.Statement);
        var elseBranch = conditional.Else == null ? null : BuildStatement(conditional.Else.Statement);

        return new IfNode(condition, thenBranch, elseBranch);
    }

    private AssignmentNode BuildAssignment(AssignmentExpressionSyntax assignment)
    {
        var target = BuildExpression(assignment.Left);
        var value = BuildExpression(assignment.Right);

        return new AssignmentNode(target, value, assignment.Kind().ToAssignmentOperator());
    }

    private ExpressionNode BuildExpression(ExpressionSyntax expression)
    {
        return expression switch
        {
            ParenthesizedExpressionSyntax parenthesized => BuildExpression(parenthesized.Expression),
            LiteralExpressionSyntax literal => BuildConstant(literal),
            IdentifierNameSyntax identifier => BuildIdentifier(identifier),
            MemberAccessExpressionSyntax access => BuildPropertyAccess(access),
            InvocationExpressionSyntax invocation => BuildMethodCall(invocation),
            ElementAccessExpressionSyntax indexer => BuildIndexer(indexer),
            LambdaExpressionSyntax lambda => BuildLambda(lambda),
            BaseObjectCreationExpressionSyntax creation => BuildConstructorCall(creation),
            BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.IsExpression) => BuildIsTypeExpression(binary),
            BinaryExpressionSyntax binary => BuildBinaryExpression(binary),
            IsPatternExpressionSyntax isPattern => BuildIsPatternExpression(isPattern),
            SwitchExpressionSyntax switchExpression => BuildSwitchExpression(switchExpression),
            InterpolatedStringExpressionSyntax interpolated => BuildInterpolatedStringAsConcatenation(interpolated),
            PrefixUnaryExpressionSyntax unary => BuildPrefixExpression(unary),
            PostfixUnaryExpressionSyntax unary => new UnaryNode(unary.Kind().ToUnaryOperator(), BuildExpression(unary.Operand), ResolveExpressionType(unary)),
            ConditionalExpressionSyntax conditional => BuildConditionalExpression(conditional),
            CastExpressionSyntax cast => new ConversionNode(BuildExpression(cast.Expression), ResolveExpressionType(cast)),
            AwaitExpressionSyntax awaited => new AwaitNode(BuildExpression(awaited.Expression), ResolveExpressionType(awaited)),
            CollectionExpressionSyntax collection => BuildCollection(collection),
            DefaultExpressionSyntax defaultValue => new ConstantNode(null, ResolveExpressionType(defaultValue)),
            _ => throw ScriptFoundryException.UnsupportedExpression(expression.Kind())
        };
    }

    private IndexerAccessNode BuildIndexer(ElementAccessExpressionSyntax indexer)
    {
        var symbol = _model.GetSymbolInfo(indexer).Symbol as IPropertySymbol
            ?? throw ScriptFoundryException.UnsupportedExpression(indexer.Kind());

        var arguments = indexer.ArgumentList.Arguments.Select(argument => BuildExpression(argument.Expression)).ToArray();
        return new IndexerAccessNode(BuildExpression(indexer.Expression), _resolver.ResolveProperty(symbol), Array.AsReadOnly(arguments));
    }

    private LambdaNode BuildLambda(LambdaExpressionSyntax lambda)
    {
        var operation = (IAnonymousFunctionOperation)_model.GetOperation(lambda)!;
        var parameters = operation.Symbol.Parameters.Select(parameter => new ScriptParameter(parameter.Name, _resolver.ResolveAllowedType(parameter.Type, _types))).ToArray();
        var body = lambda.Body is BlockSyntax block
            ? BuildBlock(block)
            : BuildLambdaExpressionBody((ExpressionSyntax)lambda.Body, operation.Symbol.ReturnsAValuelessAwaitable());

        return new LambdaNode(Array.AsReadOnly(parameters), body, ResolveExpressionType(lambda))
        {
            IsAsync = lambda.AsyncKeyword != default
        };
    }

    private CollectionNode BuildCollection(CollectionExpressionSyntax collection)
    {
        var elements = collection.Elements
            .Select(element => element is ExpressionElementSyntax expression ? BuildExpression(expression.Expression) : throw ScriptFoundryException.UnsupportedExpression(element.Kind()))
            .ToArray();

        var targetType = (_model.GetOperation(collection) as ICollectionExpressionOperation)?.Type ?? throw ScriptFoundryException.UnsupportedCollectionExpression(null);

        return new CollectionNode(Array.AsReadOnly(elements), _resolver.ResolveAllowedType(targetType, _types));
    }

    private BlockNode BuildLambdaExpressionBody(ExpressionSyntax body, bool producesNoValue)
    {
        var value = BuildExpression(body);
        StatementNode statement = producesNoValue ? new ExpressionStatementNode(value) : new ReturnNode(value);

        return new BlockNode(Array.AsReadOnly(new[]
        {
            statement
        }));
    }

    private ConstantNode BuildConstant(LiteralExpressionSyntax literal)
    {
        var value = _model.GetConstantValue(literal).Value;
        var type = literal.IsKind(SyntaxKind.NullLiteralExpression) ? typeof(string) : ResolveExpressionType(literal);

        return new ConstantNode(value, type);
    }

    private ExpressionNode BuildIdentifier(IdentifierNameSyntax identifier)
    {
        var symbol = _model.GetSymbolInfo(identifier).Symbol;

        return symbol switch
        {
            ILocalSymbol or IParameterSymbol => new VariableReferenceNode(identifier.Identifier.ValueText, ResolveExpressionType(identifier)),
            IPropertySymbol { IsStatic: false } property when _receiverInScope is { } receiver => new PropertyAccessNode(new VariableReferenceNode(receiver.Name, receiver.Type), _resolver.ResolveProperty(property)),
            IPropertySymbol property => new PropertyAccessNode(null, _resolver.ResolveProperty(property)),
            _ => throw ScriptFoundryException.UnsupportedExpression(identifier.Kind())
        };
    }

    private ExpressionNode BuildPropertyAccess(MemberAccessExpressionSyntax access)
    {
        var constant = _model.GetConstantValue(access);
        if (constant.HasValue)
        {
            return new ConstantNode(constant.Value, ResolveExpressionType(access));
        }

        var symbol = _model.GetSymbolInfo(access).Symbol;

        if (symbol is not IPropertySymbol property)
        {
            throw ScriptFoundryException.UnsupportedExpression(access.Kind());
        }

        var target = property.IsStatic ? null : BuildExpression(access.Expression);

        return new PropertyAccessNode(target, _resolver.ResolveProperty(property));
    }

    private BinaryNode BuildBinaryExpression(BinaryExpressionSyntax binary)
    {
        var left = BuildExpression(binary.Left);
        var right = BuildExpression(binary.Right);

        return new BinaryNode(left, binary.Kind().ToBinaryOperator(), right, ResolveExpressionType(binary));
    }

    private ExpressionNode BuildInterpolatedStringAsConcatenation(InterpolatedStringExpressionSyntax interpolated)
    {
        ExpressionNode emptyText = new ConstantNode(string.Empty, typeof(string));
        return interpolated.Contents
            .Select(BuildInterpolatedStringPart)
            .Aggregate(emptyText, (text, part) => new BinaryNode(text, BinaryOperator.Add, part, typeof(string)));
    }

    private ExpressionNode BuildInterpolatedStringPart(InterpolatedStringContentSyntax part)
    {
        return part switch
        {
            InterpolatedStringTextSyntax text => new ConstantNode(UnescapedTextOf(text), typeof(string)),
            InterpolationSyntax { AlignmentClause: null, FormatClause: null } interpolation => BuildExpression(interpolation.Expression),
            _ => throw ScriptFoundryException.UnsupportedExpression(part.Kind())
        };
    }

    private string UnescapedTextOf(InterpolatedStringTextSyntax text)
    {
        return _model.GetOperation(text) is IInterpolatedStringTextOperation { Text.ConstantValue: { HasValue: true, Value: string value } }
            ? value
            : throw ScriptFoundryException.UnsupportedExpression(text.Kind());
    }

    private ExpressionNode BuildPrefixExpression(PrefixUnaryExpressionSyntax unary)
    {
        var constant = _model.GetConstantValue(unary);

        if (constant.HasValue)
        {
            return new ConstantNode(constant.Value, ResolveExpressionType(unary));
        }

        return new UnaryNode(unary.Kind().ToUnaryOperator(), BuildExpression(unary.Operand), ResolveExpressionType(unary));
    }

    private ConditionalNode BuildConditionalExpression(ConditionalExpressionSyntax conditional)
    {
        var condition = BuildExpression(conditional.Condition);
        var whenTrue = BuildExpression(conditional.WhenTrue);
        var whenFalse = BuildExpression(conditional.WhenFalse);

        return new ConditionalNode(condition, whenTrue, whenFalse, ResolveExpressionType(conditional));
    }

    private ExpressionNode BuildMethodCall(InvocationExpressionSyntax invocation)
    {
        var symbol = _model.GetSymbolInfo(invocation).Symbol as IMethodSymbol ?? throw ScriptFoundryException.UnresolvedMethod();
        ScriptCompilationException.ThrowIfArgumentsAreUnsupported(invocation);
        if (symbol.MethodKind == MethodKind.LocalFunction)
        {
            return BuildLocalFunctionCall(invocation, symbol);
        }

        var operation = _model.GetOperation(invocation) as IInvocationOperation ?? throw ScriptFoundryException.UnresolvedMethod();
        if (symbol.MethodKind == MethodKind.ReducedExtension)
        {
            return BuildExtensionMethodCallAsAStaticCall(operation);
        }

        var target = BuildMethodReceiver(invocation, symbol);
        var arguments = BuildArgumentsInParameterOrder(operation.Arguments);

        return new MethodCallNode(target, _resolver.ResolveMethod(symbol), arguments, _resolver.ResolveAllowedType(symbol.ReturnType, _types));
    }

    private MethodCallNode BuildExtensionMethodCallAsAStaticCall(IInvocationOperation operation)
    {
        var staticMethod = operation.TargetMethod.TheStaticMethodOfAnExtensionCall();
        var argumentsWithTheReceiverFirst = BuildArgumentsInParameterOrder(operation.Arguments);

        return new MethodCallNode(null, _resolver.ResolveMethod(staticMethod), argumentsWithTheReceiverFirst, _resolver.ResolveAllowedType(staticMethod.ReturnType, _types));
    }

    private LocalFunctionCallNode BuildLocalFunctionCall(InvocationExpressionSyntax invocation, IMethodSymbol symbol)
    {
        var arguments = invocation.ArgumentList.Arguments
            .Select(argument => BuildExpression(argument.Expression))
            .ToArray();

        return new LocalFunctionCallNode(symbol.Name, Array.AsReadOnly(arguments), _resolver.ResolveAllowedType(symbol.ReturnType, _types));
    }

    private ExpressionNode? BuildMethodReceiver(InvocationExpressionSyntax invocation, IMethodSymbol symbol)
    {
        if (symbol.IsStatic)
        {
            return null;
        }

        if (invocation.Expression is MemberAccessExpressionSyntax access)
        {
            return BuildExpression(access.Expression);
        }

        if (_receiverInScope is { } receiver)
        {
            return new VariableReferenceNode(receiver.Name, receiver.Type);
        }

        throw ScriptFoundryException.MissingReceiver();
    }

    private ConstructorCallNode BuildConstructorCall(BaseObjectCreationExpressionSyntax creation)
    {
        var symbol = _model.GetSymbolInfo(creation).Symbol as IMethodSymbol
            ?? throw ScriptFoundryException.UnsupportedConstructor(creation);

        var arguments = creation.ArgumentList?.Arguments ?? default;
        var hasUnsupportedArguments = arguments.Any(argument => argument.RefKindKeyword != default);
        if (hasUnsupportedArguments)
        {
            throw ScriptFoundryException.UnsupportedArguments();
        }

        var operation = _model.GetOperation(creation) as IObjectCreationOperation ?? throw ScriptFoundryException.UnsupportedConstructor(creation);
        var nodes = BuildArgumentsInParameterOrder(operation.Arguments);

        return new ConstructorCallNode(_resolver.ResolveConstructor(symbol), nodes, ResolveExpressionType(creation))
        {
            Initializers = BuildPropertyInitializers(operation.Initializer)
        };
    }

    private IReadOnlyList<PropertyInitializerNode> BuildPropertyInitializers(IObjectOrCollectionInitializerOperation? initializer)
    {
        if (initializer == null)
        {
            return [];
        }

        var nodes = initializer.Initializers
            .Select(BuildPropertyInitializer)
            .ToArray();

        return Array.AsReadOnly(nodes);
    }

    private PropertyInitializerNode BuildPropertyInitializer(IOperation initializer)
    {
        var property = initializer.AsPropertyAssignmentOfTheCreatedObject() ?? throw ScriptFoundryException.UnsupportedObjectInitializer();
        var value = BuildExpression(((AssignmentExpressionSyntax)initializer.Syntax).Right);

        return new PropertyInitializerNode(_resolver.ResolveProperty(property), value);
    }

    private IReadOnlyList<ExpressionNode> BuildArgumentsInParameterOrder(IEnumerable<IArgumentOperation> arguments)
    {
        var nodes = arguments
            .OrderBy(argument => argument.Parameter!.Ordinal)
            .Select(BuildArgument)
            .ToArray();

        return Array.AsReadOnly(nodes);
    }

    private ExpressionNode BuildArgument(IArgumentOperation argument)
    {
        return argument.ArgumentKind switch
        {
            ArgumentKind.Explicit => BuildExpression(FindTheExpressionOfAnExplicitArgument(argument)),
            ArgumentKind.DefaultValue => BuildDefaultArgument(argument.Parameter!),
            _ => throw ScriptFoundryException.UnsupportedArguments()
        };
    }

    private static ExpressionSyntax FindTheExpressionOfAnExplicitArgument(IArgumentOperation argument)
    {
        return argument.Syntax switch
        {
            ArgumentSyntax syntax => syntax.Expression,
            ExpressionSyntax expression => expression,
            _ => throw ScriptFoundryException.UnsupportedArguments()
        };
    }

    private ConstantNode BuildDefaultArgument(IParameterSymbol parameter)
    {
        var type = _resolver.ResolveAllowedType(parameter.Type, _types);

        return new ConstantNode(parameter.ExplicitDefaultValue, type);
    }
}
