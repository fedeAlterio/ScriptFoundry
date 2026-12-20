using System.Globalization;

namespace ScriptFoundry;

internal sealed partial class CodeGenerator
{
    private readonly ITypeRegistry _types;
    private readonly IMethodRegistry _methods;
    private readonly IPropertyRegistry _properties;
    private readonly SafeCompilerOptions _options;
    private readonly ScriptCodeOrigin _origin;
    private int _nodeCount;
    private int _localFunctionNesting;
    private int _stepBudgets;
    private string _stepCounter = CompilerConfiguration.ExecutedStepsVariable;
    private bool _stepCounterIsABudget;
    private int _stepBudgetNesting;

    public CodeGenerator(ITypeRegistry types, IMethodRegistry methods, IPropertyRegistry properties, SafeCompilerOptions options, ScriptCodeOrigin origin)
    {
        _types = types;
        _methods = methods;
        _properties = properties;
        _options = options;
        _origin = origin;
    }

    public int DeepestStepBudgetNesting { get; private set; }

    public int StepBudgetCount => _stepBudgets;

    public string Generate(BlockNode program, Type returnType, bool isAsync)
    {
        if (_origin != ScriptCodeOrigin.Caller)
        {
            return GenerateStatement(program, 0);
        }

        if (program.CountsSteps())
        {
            return GenerateBodyInTheStepBudgetOfItsRun(program, returnType, isAsync, 0, countsAStepOnEntry: false);
        }

        return GenerateStatement(program, 0);
    }

    private void VisitNode(int depth)
    {
        var exceedsLimits = ++_nodeCount > _options.MaxAstNodes || depth > _options.MaxAstDepth;
        if (exceedsLimits)
        {
            throw ScriptFoundryException.AstTooComplex();
        }
    }

    private string GenerateStatement(StatementNode node, int depth)
    {
        VisitNode(depth);

        return node switch
        {
            BlockNode block => GenerateBlock(block, depth),
            VariableDeclarationNode variable => GenerateVariableDeclaration(variable, depth),
            AssignmentNode assignment => GenerateAssignment(assignment, depth),
            IfNode conditional => GenerateConditionalStatement(conditional, depth),
            ReturnNode result => GenerateReturn(result, depth),
            ExpressionStatementNode expression => GenerateExpressionStatement(expression, depth),
            LocalFunctionDeclarationNode function => GenerateLocalFunction(function, depth),
            WhileNode loop => GenerateWhileLoop(loop, depth),
            DoWhileNode loop => GenerateDoWhileLoop(loop, depth),
            ForNode loop => GenerateForLoop(loop, depth),
            BreakNode => "break;",
            ContinueNode => "continue;",
            SwitchStatementNode switchStatement => GenerateSwitchStatement(switchStatement, depth),
            _ => throw ScriptFoundryException.UnknownStatement()
        };
    }

    private string GenerateBlock(BlockNode block, int depth)
    {
        var statements = block.Statements.Select(statement => GenerateStatement(statement, depth + 1));

        return "{\n" + string.Join("\n", statements) + "\n}";
    }

    private string GenerateVariableDeclaration(VariableDeclarationNode variable, int depth)
    {
        return GenerateVariableDeclarationWithoutSemicolon(variable, depth) + ";";
    }

    private string GenerateVariableDeclarationWithoutSemicolon(VariableDeclarationNode variable, int depth)
    {
        var typeName = variable.Type.ToAllowedTypeName(_types);
        var name = EscapeName(variable.Name);
        var initializer = variable.Initializer == null ? string.Empty : " = " + GenerateExpression(variable.Initializer, depth + 1);

        return typeName + " " + name + initializer;
    }

    private string GenerateAssignment(AssignmentNode assignment, int depth)
    {
        return GenerateAssignmentWithoutSemicolon(assignment, depth) + ";";
    }

    private string GenerateAssignmentWithoutSemicolon(AssignmentNode assignment, int depth)
    {
        var requiresRead = assignment.Operator != AssignmentOperator.Assign;
        var target = GenerateAssignmentTarget(assignment.Target, depth + 1, requiresRead);
        var value = GenerateExpression(assignment.Value, depth + 1);

        return target + " " + assignment.Operator.ToSourceOperator() + " " + value;
    }

    private string GenerateLocalFunction(LocalFunctionDeclarationNode function, int depth)
    {
        var returnsAnUnsupportedAwaitable = function.IsAsync && !function.ReturnType.IsSupportedAwaitable();
        if (returnsAnUnsupportedAwaitable)
        {
            throw ScriptFoundryException.UnsupportedAwaitable();
        }

        var asyncModifier = function.IsAsync ? "async " : string.Empty;
        var returnType = function.ReturnType.ToAllowedTypeName(_types);
        var parameters = function.Parameters
            .Select(parameter => parameter.Type.ToAllowedTypeName(_types) + " " + EscapeName(parameter.Name))
            .Concat(CallDepthParameterDeclarations())
            .ToArray();

        _localFunctionNesting++;
        var body = GenerateStatement(function.Body, depth + 1);
        _localFunctionNesting--;

        return asyncModifier + returnType + " " + EscapeName(function.Name) + "(" + string.Join(",", parameters) + ") {\n" + CallDepthCheck() + ExecutedStepCheck() + body + "\n}";
    }

    private string GenerateWhileLoop(WhileNode loop, int depth)
    {
        var condition = GenerateExpression(loop.Condition, depth + 1);
        var body = GenerateStatement(loop.Body, depth + 1);

        return "while (" + condition + ") {\n" + ExecutedStepCheck() + body + "\n}";
    }

    private string GenerateDoWhileLoop(DoWhileNode loop, int depth)
    {
        var body = GenerateStatement(loop.Body, depth + 1);
        var condition = GenerateExpression(loop.Condition, depth + 1);

        return "do {\n" + ExecutedStepCheck() + body + "\n} while (" + condition + ");";
    }

    private string GenerateForLoop(ForNode loop, int depth)
    {
        var initializer = loop.Initializer == null ? string.Empty : GenerateVariableDeclarationWithoutSemicolon(loop.Initializer, depth + 1);
        var condition = loop.Condition == null ? string.Empty : GenerateExpression(loop.Condition, depth + 1);
        var iterators = loop.Iterators.Select(iterator => GenerateIterator(iterator, depth + 1));
        var body = GenerateStatement(loop.Body, depth + 1);

        return "for (" + initializer + "; " + condition + "; " + string.Join(", ", iterators) + ") {\n" + ExecutedStepCheck() + body + "\n}";
    }

    private string GenerateIterator(StatementNode iterator, int depth)
    {
        VisitNode(depth);

        return iterator switch
        {
            AssignmentNode assignment => GenerateAssignmentWithoutSemicolon(assignment, depth),
            ExpressionStatementNode statement => GenerateExpression(statement.Expression, depth + 1),
            _ => throw ScriptFoundryException.UnknownStatement()
        };
    }

    private IEnumerable<string> CallDepthParameterDeclarations()
    {
        if (_origin != ScriptCodeOrigin.Caller)
        {
            return [];
        }

        return ["int " + CompilerConfiguration.LocalFunctionCallDepthParameter];
    }

    private string CallDepthCheck()
    {
        if (_origin != ScriptCodeOrigin.Caller)
        {
            return string.Empty;
        }

        var limit = _options.MaxLocalFunctionCallDepth.ToString(CultureInfo.InvariantCulture);

        return LimitGuardTypeName + "." + nameof(ScriptExecutionLimitExceededException.ThrowIfCallDepthLimitIsExceeded) + "(" + CompilerConfiguration.LocalFunctionCallDepthParameter + ", " + limit + ");\n";
    }

    private string ExecutedStepCheck()
    {
        if (_origin != ScriptCodeOrigin.Caller)
        {
            return string.Empty;
        }

        var limit = _options.MaxLoopIterationsAndLocalFunctionCalls.ToString(CultureInfo.InvariantCulture);
        if (_stepCounterIsABudget)
        {
            return _stepCounter + "." + nameof(ScriptStepBudget.CountStep) + "(" + limit + "L);\n";
        }

        return LimitGuardTypeName + "." + nameof(ScriptExecutionLimitExceededException.ThrowIfStepLimitIsExceeded) + "(++" + _stepCounter + ", " + limit + "L);\n";
    }

    private string GenerateBodyInTheStepBudgetOfItsRun(BlockNode body, Type returnType, bool isAsync, int depth, bool countsAStepOnEntry)
    {
        var enclosing = (_stepCounter, _stepCounterIsABudget);
        var budget = CompilerConfiguration.ExecutedStepsVariable + "Budget" + (++_stepBudgets).ToString(CultureInfo.InvariantCulture);
        _stepCounter = budget;
        _stepCounterIsABudget = true;
        DeepestStepBudgetNesting = Math.Max(DeepestStepBudgetNesting, ++_stepBudgetNesting);
        var statements = GenerateStatement(body, depth);
        var generatedBody = countsAStepOnEntry ? "{\n" + ExecutedStepCheck() + statements + "\n}" : statements;
        _stepBudgetNesting--;
        (_stepCounter, _stepCounterIsABudget) = enclosing;

        var budgetType = typeof(ScriptStepBudget).ToScriptTypeName();
        var parameter = "(" + budgetType + " " + budget + ")";
        if (!isAsync)
        {
            return "{\nreturn " + budgetType + "." + nameof(ScriptStepBudget.Run) + "<" + returnType.ToAllowedTypeName(_types) + ">(" + parameter + " => " + generatedBody + ");\n}";
        }

        var runMethod = returnType == typeof(Task) || returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>)
            ? nameof(ScriptStepBudget.RunTaskAsync)
            : nameof(ScriptStepBudget.RunValueTaskAsync);
        if (!returnType.IsGenericType)
        {
            return "{\nawait " + budgetType + "." + runMethod + "(async " + parameter + " => " + generatedBody + ");\n}";
        }

        var resultType = returnType.GetGenericArguments()[0].ToAllowedTypeName(_types);

        return "{\nreturn await " + budgetType + "." + runMethod + "<" + resultType + ">(async " + parameter + " => " + generatedBody + ");\n}";
    }

    private static string LimitGuardTypeName => typeof(ScriptExecutionLimitExceededException).ToScriptTypeName();

    private string EscapeName(string name)
    {
        var isReserved = _origin == ScriptCodeOrigin.Caller && name.StartsWith(CompilerConfiguration.ReservedIdentifierPrefix, StringComparison.Ordinal);
        if (isReserved)
        {
            throw ScriptFoundryException.ReservedIdentifier(name);
        }

        return new ScriptIdentifier(name).Escaped;
    }

    private string GenerateConditionalStatement(IfNode conditional, int depth)
    {
        var condition = GenerateExpression(conditional.Condition, depth + 1);
        var thenBranch = GenerateStatement(conditional.Then, depth + 1);
        var elseBranch = conditional.Else == null ? string.Empty : " else {\n" + GenerateStatement(conditional.Else, depth + 1) + "\n}";

        return "if (" + condition + ") {\n" + thenBranch + "\n}" + elseBranch;
    }

    private string GenerateReturn(ReturnNode result, int depth)
    {
        var value = result.Value == null ? string.Empty : " " + GenerateExpression(result.Value, depth + 1);

        return "return" + value + ";";
    }

    private string GenerateExpressionStatement(ExpressionStatementNode statement, int depth)
    {
        if (statement.Expression is AwaitNode awaited)
        {
            return "await " + GenerateExpression(awaited.Expression, depth + 1) + ";";
        }

        return GenerateExpression(statement.Expression, depth + 1) + ";";
    }

    private string GenerateAssignmentTarget(ExpressionNode node, int depth, bool read)
    {
        return node switch
        {
            VariableReferenceNode variable => GenerateExpression(variable, depth),
            PropertyAccessNode property => GeneratePropertyAccess(property, depth, read, write: true),
            IndexerAccessNode indexer => GenerateIndexerAccess(indexer, depth, read, write: true),
            _ => throw ScriptFoundryException.InvalidAssignmentTarget()
        };
    }

    private string GenerateExpression(ExpressionNode node, int depth)
    {
        VisitNode(depth);

        return node switch
        {
            ConstantNode constant => GenerateConstant(constant),
            VariableReferenceNode variable => GenerateVariableReference(variable),
            BinaryNode binary => GenerateBinaryExpression(binary, depth),
            UnaryNode unary => GenerateUnaryExpression(unary, depth),
            ConditionalNode conditional => GenerateConditionalExpression(conditional, depth),
            ConversionNode conversion => GenerateConversion(conversion, depth),
            AwaitNode awaited => GenerateAwait(awaited, depth),
            PropertyAccessNode property => GeneratePropertyAccess(property, depth, read: true, write: false),
            MethodCallNode call => GenerateMethodCall(call, depth),
            IndexerAccessNode indexer => GenerateIndexerAccess(indexer, depth, read: true, write: false),
            LambdaNode lambda => GenerateCallback(lambda, depth),
            ConstructorCallNode constructor => GenerateConstructorCall(constructor, depth),
            CollectionNode collection => GenerateCollection(collection, depth),
            LocalFunctionCallNode call => GenerateLocalFunctionCall(call, depth),
            IsPatternNode isPattern => GenerateIsPattern(isPattern, depth),
            SwitchExpressionNode switchExpression => GenerateSwitchExpression(switchExpression, depth),
            _ => throw ScriptFoundryException.UnknownExpression()
        };
    }

    private string GenerateLocalFunctionCall(LocalFunctionCallNode call, int depth)
    {
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, call.ReturnType);
        var arguments = call.Arguments
            .Select(argument => "(" + GenerateExpression(argument, depth + 1) + ")")
            .Concat(CallDepthArguments());

        return EscapeName(call.Name) + "(" + string.Join(",", arguments) + ")";
    }

    private IEnumerable<string> CallDepthArguments()
    {
        if (_origin != ScriptCodeOrigin.Caller)
        {
            return [];
        }

        var depth = _localFunctionNesting > 0 ? CompilerConfiguration.LocalFunctionCallDepthParameter + " + 1" : "1";

        return [depth];
    }

    private string GenerateIndexerAccess(IndexerAccessNode node, int depth, bool read, bool write)
    {
        var property = node.Property;
        var targetType = node.Target.GetExpressionType();
        var canRead = !read || _types.AllowsProperty(_properties, property, false, targetType);
        var canWrite = !write || _types.AllowsProperty(_properties, property, true, targetType);
        var indexParameters = property.GetIndexParameters();
        var isAllowed = canRead && canWrite && property.CanRegisterForScripts(read, write) && indexParameters.Length == node.Arguments.Count;
        if (!isAllowed)
        {
            throw ScriptFoundryException.PropertyNotAllowed(property);
        }

        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, property.PropertyType);
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, property.DeclaringType!);
        var target = GenerateExpression(node.Target, depth + 1);
        var arguments = node.Arguments.Select((argument, index) => "(" + indexParameters[index].ParameterType.ToAllowedTypeName(_types) + ")(" + GenerateExpression(argument, depth + 1) + ")");
        return "(" + target + ")[" + string.Join(",", arguments) + "]";
    }

    private string GenerateCallback(LambdaNode lambda, int depth)
    {
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, lambda.Type);
        var invocation = lambda.Type.IsRuntimeFunc() ? lambda.Type.GetMethod(nameof(Func<>.Invoke)) : null;
        var parametersMatch = invocation != null && invocation.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(lambda.Parameters.Select(parameter => parameter.Type));
        if (!parametersMatch)
        {
            throw ScriptFoundryException.InvalidCallback();
        }

        var returnsASupportedAwaitable = invocation!.ReturnType.IsSupportedAwaitable();
        if (lambda.IsAsync && !returnsASupportedAwaitable)
        {
            throw ScriptFoundryException.InvalidCallback();
        }

        var parameters = lambda.Parameters.Select(parameter => parameter.Type.ToAllowedTypeName(_types) + " " + EscapeName(parameter.Name));
        var asyncModifier = lambda.IsAsync ? "async " : string.Empty;
        return "((" + lambda.Type.ToAllowedTypeName(_types) + ")(" + asyncModifier + "(" + string.Join(",", parameters) + ") => " + GenerateCallbackBody(lambda, invocation.ReturnType, depth + 1) + "))";
    }

    private string GenerateCallbackBody(LambdaNode lambda, Type returnType, int depth)
    {
        if (_origin == ScriptCodeOrigin.Caller)
        {
            return GenerateBodyInTheStepBudgetOfItsRun(lambda.Body, returnType, lambda.IsAsync, depth, countsAStepOnEntry: true);
        }

        return GenerateStatement(lambda.Body, depth);
    }

    private string GenerateConstant(ConstantNode constant)
    {
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, constant.Type);
        var literal = constant.ToScriptLiteral();

        return literal.StartsWith('-') ? "(" + literal + ")" : literal;
    }

    private string GenerateVariableReference(VariableReferenceNode variable)
    {
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, variable.Type);

        return EscapeName(variable.Name);
    }

    private string GenerateBinaryExpression(BinaryNode binary, int depth)
    {
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, binary.Type);

        var left = GenerateExpression(binary.Left, depth + 1);
        var right = GenerateExpression(binary.Right, depth + 1);

        return "(" + left + " " + binary.Operator.ToSourceOperator() + " " + right + ")";
    }

    private string GenerateUnaryExpression(UnaryNode unary, int depth)
    {
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, unary.Type);

        var modifiesOperand = unary.Operator is UnaryOperator.PreIncrement or UnaryOperator.PreDecrement or UnaryOperator.PostIncrement or UnaryOperator.PostDecrement;
        var operand = modifiesOperand ? GenerateAssignmentTarget(unary.Operand, depth + 1, read: true) : GenerateExpression(unary.Operand, depth + 1);

        return unary.Operator.ApplyToOperand(operand);
    }

    private string GenerateConditionalExpression(ConditionalNode conditional, int depth)
    {
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, conditional.Type);

        var condition = GenerateExpression(conditional.Condition, depth + 1);
        var whenTrue = GenerateExpression(conditional.WhenTrue, depth + 1);
        var whenFalse = GenerateExpression(conditional.WhenFalse, depth + 1);

        return "(" + condition + " ? " + whenTrue + " : " + whenFalse + ")";
    }

    private string GenerateConversion(ConversionNode conversion, int depth)
    {
        var typeName = conversion.Type.ToAllowedTypeName(_types);
        var expression = GenerateExpression(conversion.Expression, depth + 1);

        return "((" + typeName + ")" + expression + ")";
    }

    private string GenerateAwait(AwaitNode awaited, int depth)
    {
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, awaited.ResultType);

        return "(await " + GenerateExpression(awaited.Expression, depth + 1) + ")";
    }

    private string GenerateMethodCall(MethodCallNode call, int depth)
    {
        ScriptCompilationException.ThrowIfMethodCallIsNotAllowed(call, _methods, _types);
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, call.ReturnType);

        var method = call.Method;
        var declaringType = method.DeclaringType!.ToAllowedTypeName(_types);
        var receiver = call.Target == null ? declaringType : "(" + GenerateExpression(call.Target, depth + 1) + ")";
        var parameters = method.GetParameters();
        var arguments = call.Arguments.Select((argument, index) => "(" + parameters[index].ParameterType.ToAllowedTypeName(_types) + ")(" + GenerateExpression(argument, depth + 1) + ")");

        var genericArguments = method.IsGenericMethod
            ? "<" + string.Join(",", method.GetGenericArguments().Select(type => type.ToAllowedTypeName(_types))) + ">"
            : string.Empty;

        return receiver + "." + new ScriptIdentifier(method.Name).Escaped + genericArguments + "(" + string.Join(",", arguments) + ")";
    }

    private string GeneratePropertyAccess(PropertyAccessNode node, int depth, bool read, bool write)
    {
        ScriptCompilationException.ThrowIfPropertyAccessIsNotAllowed(node, _properties, _types, read, write);
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, node.Property.PropertyType);

        var declaringType = node.Property.DeclaringType!.ToAllowedTypeName(_types);
        var receiver = node.Target == null ? declaringType : "(" + GenerateExpression(node.Target, depth + 1) + ")";

        return receiver + "." + new ScriptIdentifier(node.Property.Name).Escaped;
    }

    private string GenerateConstructorCall(ConstructorCallNode call, int depth)
    {
        ScriptCompilationException.ThrowIfConstructorCallIsNotAllowed(call, _types);
        var typeName = call.Type.ToAllowedTypeName(_types);
        var parameters = call.Constructor.GetParameters();
        var arguments = call.Arguments
            .Select((argument, index) => "(" + parameters[index].ParameterType.ToAllowedTypeName(_types) + ")(" + GenerateExpression(argument, depth + 1) + ")");
        var initializers = call.Initializers.Select(initializer => GeneratePropertyInitializer(initializer, call.Type, depth + 1));
        var initializerList = call.Initializers.Count == 0 ? string.Empty : " { " + string.Join(", ", initializers) + " }";

        return "new " + typeName + "(" + string.Join(",", arguments) + ")" + initializerList;
    }

    private string GenerateCollection(CollectionNode collection, int depth)
    {
        ScriptCompilationException.ThrowIfCollectionTypeIsNotAllowed(_types, collection.Type);
        var elements = collection.Elements.Select(element => GenerateExpression(element, depth + 1));

        return "((" + collection.Type.ToAllowedTypeName(_types) + ")[" + string.Join(", ", elements) + "])";
    }

    private string GeneratePropertyInitializer(PropertyInitializerNode initializer, Type createdType, int depth)
    {
        ScriptCompilationException.ThrowIfPropertyInitializationIsNotAllowed(initializer, createdType, _properties, _types);
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, initializer.Property.PropertyType);
        var value = GenerateExpression(initializer.Value, depth + 1);

        return new ScriptIdentifier(initializer.Property.Name).Escaped + " = (" + initializer.Property.PropertyType.ToAllowedTypeName(_types) + ")(" + value + ")";
    }
}
