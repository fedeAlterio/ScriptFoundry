using System.Reflection;
using ScriptFoundry.Tests.Helpers;

namespace ScriptFoundry.Tests;

public sealed class DelegateIdentityTests
{
    public static TheoryData<Type> RuntimeFuncTypes => DelegateIdentityTestHelpers.CreateRuntimeFuncCases();

    [Fact]
    public void RejectsAnIdenticalFuncFullNameFromAnotherAssembly()
    {
        var counterfeit = DelegateIdentityTestHelpers.CreateCounterfeitFuncType(typeof(Func<>).FullName!);
        Assert.Equal(typeof(Func<int>).FullName, counterfeit.FullName);
        Assert.NotEqual(typeof(Func<int>).Assembly, counterfeit.Assembly);

        var compiler = new SafeCompiler();
        var exception = Assert.Throws<TargetInvocationException>(() =>
            compiler.CompileAndInvokeIntegerFunc(counterfeit, "return 7;"));

        Assert.IsType<ArgumentException>(exception.InnerException);
    }

    [Fact]
    public void RejectsADelegateWhoseNameOnlyStartsWithFunc()
    {
        var counterfeit = DelegateIdentityTestHelpers.CreateCounterfeitFuncType("System.Func`1Counterfeit");
        var compiler = new SafeCompiler();
        var exception = Assert.Throws<TargetInvocationException>(() =>
            compiler.CompileAndInvokeIntegerFunc(counterfeit, "return 7;"));

        Assert.IsType<ArgumentException>(exception.InnerException);
    }

    [Theory]
    [MemberData(nameof(RuntimeFuncTypes))]
    public void AcceptsEveryRuntimeFuncArity(Type delegateType)
    {
        var compiler = new SafeCompiler();
        var result = compiler.CompileAndInvokeIntegerFunc(delegateType, "return 7;");

        Assert.Equal(7, result);
    }
}
