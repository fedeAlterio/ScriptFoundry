using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace ScriptFoundry;

internal sealed partial class ScriptSemanticAnalyzer
{
    private SwitchStatementNode BuildSwitchStatement(SwitchStatementSyntax switchStatement)
    {
        var operation = _model.GetOperation(switchStatement) as ISwitchOperation ?? throw ScriptFoundryException.UnsupportedStatement(switchStatement.Kind());
        var sections = switchStatement.Sections
            .Zip(operation.Cases, BuildSwitchSection)
            .ToArray();

        return new SwitchStatementNode(BuildExpression(switchStatement.Expression), Array.AsReadOnly(sections));
    }

    private SwitchSectionNode BuildSwitchSection(SwitchSectionSyntax section, ISwitchCaseOperation operation)
    {
        var labels = operation.Clauses
            .Select(BuildSwitchLabel)
            .ToArray();
        var statements = section.Statements
            .Select(BuildStatement)
            .ToArray();

        return new SwitchSectionNode(Array.AsReadOnly(labels), Array.AsReadOnly(statements));
    }

    private SwitchLabelNode BuildSwitchLabel(ICaseClauseOperation clause)
    {
        return (clause, clause.Syntax) switch
        {
            (IDefaultCaseClauseOperation, DefaultSwitchLabelSyntax) => new DefaultLabelNode(),
            (ISingleValueCaseClauseOperation, CaseSwitchLabelSyntax label) => new CasePatternLabelNode(new ConstantPatternNode(BuildExpression(label.Value)), null),
            (IPatternCaseClauseOperation pattern, CasePatternSwitchLabelSyntax label) => new CasePatternLabelNode(BuildPattern(pattern.Pattern), BuildGuard(label.WhenClause)),
            (IPatternCaseClauseOperation pattern, CaseSwitchLabelSyntax) => new CasePatternLabelNode(BuildPattern(pattern.Pattern), null),
            _ => throw ScriptFoundryException.UnsupportedOperation(clause.Kind)
        };
    }

    private ExpressionNode? BuildGuard(WhenClauseSyntax? guard)
    {
        return guard == null ? null : BuildExpression(guard.Condition);
    }

    private SwitchExpressionNode BuildSwitchExpression(SwitchExpressionSyntax switchExpression)
    {
        var operation = _model.GetOperation(switchExpression) as ISwitchExpressionOperation ?? throw ScriptFoundryException.UnsupportedExpression(switchExpression.Kind());
        var arms = switchExpression.Arms
            .Zip(operation.Arms, BuildSwitchExpressionArm)
            .ToArray();

        return new SwitchExpressionNode(BuildExpression(switchExpression.GoverningExpression), Array.AsReadOnly(arms), ResolveExpressionType(switchExpression));
    }

    private SwitchExpressionArmNode BuildSwitchExpressionArm(SwitchExpressionArmSyntax arm, ISwitchExpressionArmOperation operation)
    {
        return new SwitchExpressionArmNode(BuildPattern(operation.Pattern), BuildGuard(arm.WhenClause), BuildExpression(arm.Expression));
    }

    private IsPatternNode BuildIsPatternExpression(IsPatternExpressionSyntax isPattern)
    {
        var operation = _model.GetOperation(isPattern) as IIsPatternOperation ?? throw ScriptFoundryException.UnsupportedExpression(isPattern.Kind());

        return new IsPatternNode(BuildExpression(isPattern.Expression), BuildPattern(operation.Pattern));
    }

    private IsPatternNode BuildIsTypeExpression(BinaryExpressionSyntax isType)
    {
        PatternNode pattern = _model.GetOperation(isType) switch
        {
            IIsTypeOperation operation => new TypePatternNode(_resolver.ResolveAllowedType(operation.TypeOperand, _types)),
            IIsPatternOperation operation => BuildPattern(operation.Pattern),
            _ => throw ScriptFoundryException.UnsupportedExpression(isType.Kind())
        };

        return new IsPatternNode(BuildExpression(isType.Left), pattern);
    }

    private PatternNode BuildPattern(IPatternOperation pattern)
    {
        return pattern switch
        {
            IConstantPatternOperation constant => new ConstantPatternNode(BuildExpression(ExpressionSyntaxOf(constant.Value))),
            IRelationalPatternOperation relational => new RelationalPatternNode(relational.OperatorKind.ToRelationalPatternOperator(), BuildExpression(ExpressionSyntaxOf(relational.Value))),
            ITypePatternOperation type => new TypePatternNode(_resolver.ResolveAllowedType(type.MatchedType, _types)),
            IDeclarationPatternOperation declaration => BuildDeclarationPattern(declaration),
            IDiscardPatternOperation => new DiscardPatternNode(),
            INegatedPatternOperation negated => new NotPatternNode(BuildPattern(negated.Pattern)),
            IBinaryPatternOperation binary => new BinaryPatternNode(BuildPattern(binary.LeftPattern), binary.OperatorKind.ToPatternCombinator(), BuildPattern(binary.RightPattern)),
            IRecursivePatternOperation { DeconstructionSubpatterns.Length: 0, DeclaredSymbol: null, DeconstructSymbol: null } recursive => BuildPropertyPattern(recursive),
            _ => throw ScriptFoundryException.UnsupportedOperation(pattern.Kind)
        };
    }

    private static ExpressionSyntax ExpressionSyntaxOf(IOperation value)
    {
        return value.Syntax as ExpressionSyntax ?? throw ScriptFoundryException.UnsupportedExpression(value.Syntax.Kind());
    }

    private PatternNode BuildDeclarationPattern(IDeclarationPatternOperation declaration)
    {
        return declaration switch
        {
            { DeclaredSymbol: null, MatchesNull: true } => new DiscardPatternNode(),
            { DeclaredSymbol: null } => new TypePatternNode(_resolver.ResolveAllowedType(declaration.MatchedType!, _types)),
            { DeclaredSymbol: ILocalSymbol local, MatchesNull: true } => new VarPatternNode(local.Name, _resolver.ResolveAllowedType(local.Type, _types)),
            { DeclaredSymbol: ILocalSymbol local } => new DeclarationPatternNode(_resolver.ResolveAllowedType(declaration.MatchedType!, _types), local.Name),
            _ => throw ScriptFoundryException.UnsupportedOperation(declaration.Kind)
        };
    }

    private PropertyPatternNode BuildPropertyPattern(IRecursivePatternOperation recursive)
    {
        var properties = recursive.PropertySubpatterns
            .Select(BuildPropertySubpattern)
            .ToArray();

        return new PropertyPatternNode(_resolver.ResolveAllowedType(recursive.NarrowedType, _types), Array.AsReadOnly(properties));
    }

    private PropertySubpatternNode BuildPropertySubpattern(IPropertySubpatternOperation subpattern)
    {
        return BuildPropertySubpatternOfMember(subpattern.Member, BuildPattern(subpattern.Pattern));
    }

    private PropertySubpatternNode BuildPropertySubpatternOfMember(IOperation member, PatternNode pattern)
    {
        if (member is not IPropertyReferenceOperation { Arguments.Length: 0 } property)
        {
            throw ScriptFoundryException.UnsupportedOperation(member.Kind);
        }

        var subpattern = new PropertySubpatternNode(_resolver.ResolveProperty(property.Property), pattern);

        return property.Instance switch
        {
            null or IInstanceReferenceOperation { ReferenceKind: InstanceReferenceKind.PatternInput } => subpattern,
            IPropertyReferenceOperation { Type: { } owner } outer => BuildPropertySubpatternOfMember(outer, new PropertyPatternNode(_resolver.ResolveAllowedType(owner, _types), Array.AsReadOnly(new[]
            {
                subpattern
            }))),
            _ => throw ScriptFoundryException.UnsupportedOperation(property.Instance.Kind)
        };
    }
}
