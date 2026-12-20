namespace ScriptFoundry.Tests;

public enum PatternOrderStatus
{
    Draft,
    Approved,
    Shipped
}

public sealed class PatternOrder
{
    public PatternOrderStatus Status { get; init; }

    public int Quantity { get; init; }

    public PatternSite? Site { get; init; }
}

public sealed class PatternSite
{
    public string Name { get; init; } = string.Empty;
}

public sealed class OpaquePatternBatch
{
    public int Size { get; init; }
}

public sealed class SwitchAndPatternTests
{
    [Theory]
    [InlineData(1, "one")]
    [InlineData(2, "two or three")]
    [InlineData(3, "two or three")]
    [InlineData(-4, "negative")]
    [InlineData(9, "other")]
    public void SwitchStatementsSupportConstantRelationalAndDefaultLabels(int value, string expected)
    {
        using var script = CreateCompiler().Compile<Func<int, string>>("""
            var text = "";
            switch (x)
            {
                case 1:
                    text = "one";
                    break;
                case 2:
                case 3:
                    text = "two or three";
                    break;
                case < 0 when x != -1:
                    text = "negative";
                    break;
                default:
                    text = "other";
                    break;
            }

            return text;
            """, "x");

        Assert.Equal(expected, script.Function(value));
    }

    [Fact]
    public void SwitchStatementsInsideLoopsKeepBreakAndContinueSemantics()
    {
        using var script = CreateCompiler().Compile<Func<int, int>>("""
            var total = 0;
            for (var i = 0; i < x; i++)
            {
                switch (i % 3)
                {
                    case 0:
                        continue;
                    case 1:
                        total += 10;
                        break;
                    default:
                        total += 1;
                        break;
                }
            }

            return total;
            """, "x");

        Assert.Equal(22, script.Function(6));
    }

    [Theory]
    [InlineData(0, "zero")]
    [InlineData(5, "small")]
    [InlineData(50, "large")]
    [InlineData(-1, "negative")]
    public void SwitchExpressionsSupportRelationalAndCombinedPatterns(int value, string expected)
    {
        using var script = CreateCompiler().Compile<Func<int, string>>("""
            return x switch
            {
                0 => "zero",
                > 0 and <= 10 => "small",
                var n when n > 10 => "large",
                _ => "negative"
            };
            """, "x");

        Assert.Equal(expected, script.Function(value));
    }

    [Theory]
    [InlineData(PatternOrderStatus.Draft, 0)]
    [InlineData(PatternOrderStatus.Approved, 1)]
    [InlineData(PatternOrderStatus.Shipped, 2)]
    public void EnumConstantsMatchInSwitchStatementsAndExpressions(PatternOrderStatus status, int expected)
    {
        using var script = CreateCompiler().Compile<Func<PatternOrderStatus, int>>("""
            var fromStatement = -1;
            switch (status)
            {
                case ScriptFoundry.Tests.PatternOrderStatus.Draft:
                    fromStatement = 0;
                    break;
                case ScriptFoundry.Tests.PatternOrderStatus.Approved:
                    fromStatement = 1;
                    break;
                default:
                    fromStatement = 2;
                    break;
            }

            var fromExpression = status switch
            {
                ScriptFoundry.Tests.PatternOrderStatus.Draft => 0,
                ScriptFoundry.Tests.PatternOrderStatus.Approved => 1,
                _ => 2
            };

            return fromStatement == fromExpression ? fromStatement : -1;
            """, "status");

        Assert.Equal(expected, script.Function(status));
    }

    [Fact]
    public void IsSupportsNullTypeDeclarationAndNegatedPatterns()
    {
        using var script = CreateCompiler().Compile<Func<object?, string>>("""
            if (value is null)
            {
                return "null";
            }

            if (value is int number && number > 3)
            {
                return "big " + number;
            }

            if (value is string)
            {
                return "text";
            }

            return value is not int ? "other" : "small";
            """, "value");

        Assert.Equal(["null", "big 7", "small", "text", "other"], new object?[] { null, 7, 2, "a", 1.5 }.Select(script.Function));
    }

    [Fact]
    public void PropertyPatternsReadRegisteredProperties()
    {
        using var script = CreateCompiler().Compile<Func<PatternOrder, string>>("""
            return order switch
            {
                { Status: ScriptFoundry.Tests.PatternOrderStatus.Shipped } => "shipped",
                { Quantity: > 100, Site.Name: "north" } => "large north",
                { Site: null } => "no site",
                _ => "other"
            };
            """, "order");

        Assert.Equal("shipped", script.Function(new PatternOrder { Status = PatternOrderStatus.Shipped }));
        Assert.Equal("large north", script.Function(new PatternOrder { Quantity = 200, Site = new PatternSite { Name = "north" } }));
        Assert.Equal("no site", script.Function(new PatternOrder { Quantity = 200 }));
        Assert.Equal("other", script.Function(new PatternOrder { Quantity = 1, Site = new PatternSite() }));
    }

    [Fact]
    public void PropertyPatternsOnTypesWithoutMemberAccessAreRejected()
    {
        Assert.Throws<ScriptCompilationException>(() => CreateCompiler().Compile<Func<OpaquePatternBatch, bool>>("return batch is { Size: 1 };", "batch"));
    }

    [Fact]
    public void TypePatternsOfUnregisteredTypesAreRejected()
    {
        Assert.Throws<ScriptCompilationException>(() => CreateCompiler().Compile<Func<object, bool>>("return value is System.IO.FileInfo;", "value"));
        Assert.Throws<ScriptCompilationException>(() => CreateCompiler().Compile<Func<object, bool>>("return value is System.IO.FileInfo file;", "value"));
    }

    [Fact]
    public void GotoCaseIsRejected()
    {
        Assert.Throws<ScriptCompilationException>(() => CreateCompiler().Compile<Func<int, int>>("""
            switch (x)
            {
                case 1:
                    goto case 2;
                case 2:
                    return 2;
            }

            return 0;
            """, "x"));
    }

    [Fact]
    public void LoopsInsideSwitchSectionsCountSteps()
    {
        var compiler = new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = CreateTypes(),
            Options = new SafeCompilerOptions
            {
                MaxLoopIterationsAndLocalFunctionCalls = 10
            }
        });
        using var script = compiler.Compile<Func<int, int>>("""
            switch (x)
            {
                default:
                    while (true)
                    {
                    }
            }
            """, "x");

        Assert.Throws<ScriptExecutionLimitExceededException>(() => script.Function(1));
    }

    [Fact]
    public void TheAstExposesPatternsInSourceOrder()
    {
        var analysis = CreateCompiler().Analyze<Func<int, bool>>("return x is > 1 and not 5;", "x");
        var nodes = ScriptAst.NodesInSourceOrder(analysis.Ast);

        Assert.Single(nodes.OfType<IsPatternNode>());
        Assert.Equal(new object?[] { 1, 5 }, nodes.OfType<ConstantNode>().Select(constant => constant.Value));
    }

    private static SafeCompiler CreateCompiler()
    {
        return new SafeCompiler(new SafeCompilerConfiguration
        {
            Types = CreateTypes()
        });
    }

    private static TypeRegistry CreateTypes()
    {
        var types = new TypeRegistry();
        types.Register(typeof(object));
        types.Register(typeof(PatternOrderStatus));
        types.Register(typeof(PatternOrder), TypeAccess.PublicMembers);
        types.Register(typeof(PatternSite), TypeAccess.PublicMembers);
        types.Register(typeof(OpaquePatternBatch));

        return types;
    }
}
