using System.Reflection;
using Microsoft.CodeAnalysis.CSharp;

namespace ScriptFoundry.Tests;

public sealed class ScriptContextSourceWriterTests
{
    public static TheoryData<string> ConfigurationNames => [.. ContextSourceTestConfigurations.ConfigurationsByName.Keys];

    [Theory]
    [MemberData(nameof(ConfigurationNames))]
    public void WriteContextSource_ProducesTheSameSourceAsBeforeTheSplit(string configurationName)
    {
        var configuration = ContextSourceTestConfigurations.ConfigurationsByName[configurationName];
        var expected = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ContextSource", "Expected", configurationName + ".txt"));

        var written = ScriptContextSourceWriter.WriteContextSource(DescriptionOf(configuration), ContextSourceTestConfigurations.NamespaceName);

        Assert.Equal(expected, written);
    }

    [Fact]
    public void WriteContextSource_RejectsAVariableNestedUnderAnotherVariable()
    {
        var description = new ScriptContextDescription(
            "global::A",
            "global::A",
            [
                new ScriptContextVariableDescription("a", "int", false, null),
                new ScriptContextVariableDescription("a.b", "int", false, null)
            ],
            [],
            [],
            new RootMembersStayUnderVariables(),
            new ScriptContextAccessorNames("Read", "Write", "ReadHost", "Call"));

        var conflict = Assert.Throws<ScriptContextSchemaConflictException>(() => ScriptContextSourceWriter.WriteContextSource(description, "N"));

        Assert.Equal("a.b", conflict.Path);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a\"b")]
    [InlineData("\n\t\\\0\a\b\f\v\r")]
    [InlineData("\u2028\u2029\u0085")]
    [InlineData("\u00e8\u20ac\ud83d\ude00")]
    [InlineData("\ud800")]
    [InlineData("x\udc00y")]
    [InlineData("\U000E0001")]
    public void ToStringLiteral_MatchesRoslyn(string value)
    {
        Assert.Equal(SymbolDisplay.FormatLiteral(value, true), ScriptLiteralHelpers.ToStringLiteral(value));
    }

    [Fact]
    public void ToStringLiteral_MatchesRoslynForEveryCharacter()
    {
        var mismatches = Enumerable.Range(0, char.MaxValue + 1)
            .Select(code => ((char)code).ToString())
            .Where(value => SymbolDisplay.FormatLiteral(value, true) != ScriptLiteralHelpers.ToStringLiteral(value))
            .ToArray();

        Assert.Empty(mismatches);
    }

    private static ScriptContextDescription DescriptionOf(ScriptContextSchemaConfiguration configuration)
    {
        var helpers = typeof(ScriptContextSchema).Assembly.GetType("ScriptFoundry.ScriptContextSchemaHelpers")!;
        var toDescription = helpers.GetMethod("ToContextDescription", BindingFlags.NonPublic | BindingFlags.Static)!;
        return (ScriptContextDescription)toDescription.Invoke(null, [configuration])!;
    }
}
