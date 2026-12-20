namespace ScriptFoundry;

internal sealed partial class CodeGenerator
{
    private string GenerateSwitchStatement(SwitchStatementNode switchStatement, int depth)
    {
        var value = GenerateExpression(switchStatement.Value, depth + 1);
        var sections = switchStatement.Sections.Select(section => GenerateSwitchSection(section, depth + 1));

        return "switch (" + value + ") {\n" + string.Join("\n", sections) + "\n}";
    }

    private string GenerateSwitchSection(SwitchSectionNode section, int depth)
    {
        VisitNode(depth);
        var labels = section.Labels.Select(label => GenerateSwitchLabel(label, depth + 1));
        var statements = section.Statements.Select(statement => GenerateStatement(statement, depth + 1));

        return string.Join("\n", labels) + "\n" + string.Join("\n", statements);
    }

    private string GenerateSwitchLabel(SwitchLabelNode label, int depth)
    {
        VisitNode(depth);

        return label switch
        {
            CasePatternLabelNode pattern => "case " + GeneratePattern(pattern.Pattern, depth + 1) + GenerateGuard(pattern.Guard, depth + 1) + ":",
            DefaultLabelNode => "default:",
            _ => throw ScriptFoundryException.UnknownStatement()
        };
    }

    private string GenerateGuard(ExpressionNode? guard, int depth)
    {
        return guard == null ? string.Empty : " when " + GenerateExpression(guard, depth);
    }

    private string GenerateIsPattern(IsPatternNode isPattern, int depth)
    {
        var value = GenerateExpression(isPattern.Value, depth + 1);
        var pattern = GeneratePattern(isPattern.Pattern, depth + 1);

        return "(" + value + " is " + pattern + ")";
    }

    private string GenerateSwitchExpression(SwitchExpressionNode switchExpression, int depth)
    {
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, switchExpression.Type);
        var value = GenerateExpression(switchExpression.Value, depth + 1);
        var arms = switchExpression.Arms.Select(arm => GenerateSwitchExpressionArm(arm, depth + 1));

        return "(" + value + " switch {\n" + string.Join(",\n", arms) + "\n})";
    }

    private string GenerateSwitchExpressionArm(SwitchExpressionArmNode arm, int depth)
    {
        VisitNode(depth);
        var pattern = GeneratePattern(arm.Pattern, depth + 1);
        var guard = GenerateGuard(arm.Guard, depth + 1);
        var value = GenerateExpression(arm.Value, depth + 1);

        return pattern + guard + " => " + value;
    }

    private string GeneratePattern(PatternNode pattern, int depth)
    {
        VisitNode(depth);

        return pattern switch
        {
            ConstantPatternNode constant => GenerateExpression(constant.Value, depth + 1),
            RelationalPatternNode relational => "(" + relational.Operator.ToSourceOperator() + " " + GenerateExpression(relational.Value, depth + 1) + ")",
            TypePatternNode type => type.Type.ToAllowedTypeName(_types),
            DeclarationPatternNode declaration => declaration.Type.ToAllowedTypeName(_types) + " " + EscapeName(declaration.Name),
            VarPatternNode variable => GenerateVarPattern(variable),
            DiscardPatternNode => "var _",
            NotPatternNode negated => "(not " + GeneratePattern(negated.Pattern, depth + 1) + ")",
            BinaryPatternNode binary => "(" + GeneratePattern(binary.Left, depth + 1) + " " + binary.Combinator.ToSourceKeyword() + " " + GeneratePattern(binary.Right, depth + 1) + ")",
            PropertyPatternNode properties => GeneratePropertyPattern(properties, depth),
            _ => throw ScriptFoundryException.UnknownExpression()
        };
    }

    private string GenerateVarPattern(VarPatternNode variable)
    {
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(_types, variable.Type);

        return "var " + EscapeName(variable.Name);
    }

    private string GeneratePropertyPattern(PropertyPatternNode pattern, int depth)
    {
        var typeName = pattern.Type.ToAllowedTypeName(_types);
        var subpatterns = pattern.Properties.Select(subpattern => GeneratePropertySubpattern(subpattern, pattern.Type, depth + 1));

        return typeName + " { " + string.Join(", ", subpatterns) + " }";
    }

    private string GeneratePropertySubpattern(PropertySubpatternNode subpattern, Type matchedType, int depth)
    {
        VisitNode(depth);
        ScriptCompilationException.ThrowIfPropertySubpatternIsNotAllowed(subpattern, matchedType, _properties, _types);

        return new ScriptIdentifier(subpattern.Property.Name).Escaped + ": " + GeneratePattern(subpattern.Pattern, depth + 1);
    }
}
