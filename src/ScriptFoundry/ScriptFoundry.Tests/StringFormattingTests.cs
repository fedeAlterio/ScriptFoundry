namespace ScriptFoundry.Tests;

public sealed class StringFormattingTests
{
    [Fact]
    public void InterpolationAcceptsNumbersBooleansCharsAndStrings()
    {
        using var script = new SafeCompiler().Compile<Func<int, long, bool, char, string, string>>(
            "return $\"{arg0}/{arg1} {arg2} {arg3}{arg4}\";");

        Assert.Equal("20/7 True xy", script.Function(20, 7, true, 'x', "y"));
    }

    [Fact]
    public void InterpolationKeepsEscapedBracesAndEscapeSequences()
    {
        using var script = new SafeCompiler().Compile<Func<int, string>>("return $\"{{n}}=\\\"{arg0}\\\"\\n\";");

        Assert.Equal("{n}=\"5\"\n", script.Function(5));
    }

    [Fact]
    public void InterpolationOfALocalComputedFromInputsWorks()
    {
        using var script = new SafeCompiler().Compile<Func<int, string>>("int doubled = arg0 * 2;\nreturn $\"{doubled}\";");

        Assert.Equal("42", script.Function(21));
    }

    [Fact]
    public void ConcatenationAcceptsNumbersAndBooleans()
    {
        using var script = new SafeCompiler().Compile<Func<int, bool, string>>("string text = \"n=\" + arg0; text += arg1; return text;");

        Assert.Equal("n=3True", script.Function(3, true));
    }

    [Fact]
    public void InterpolationOfAValueWithoutASafeTextFormIsRejected()
    {
        var compiler = new SafeCompiler(new SafeCompilerConfigurationBuilder().AllowType<object>().Build());

        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<object, string>>("return $\"{arg0}\";"));
    }

    [Fact]
    public void ConcatenationOfAValueWithoutASafeTextFormIsRejected()
    {
        var compiler = new SafeCompiler(new SafeCompilerConfigurationBuilder().AllowType<object>().Build());

        Assert.Throws<ScriptCompilationException>(() => compiler.Compile<Func<object, string>>("return \"x\" + arg0;"));
    }

    [Theory]
    [InlineData("return $\"{arg0:0.0}\";")]
    [InlineData("return $\"{arg0,5}\";")]
    public void InterpolationWithFormatOrAlignmentIsRejected(string source)
    {
        Assert.Throws<ScriptCompilationException>(() => new SafeCompiler().Compile<Func<double, string>>(source));
    }
}
