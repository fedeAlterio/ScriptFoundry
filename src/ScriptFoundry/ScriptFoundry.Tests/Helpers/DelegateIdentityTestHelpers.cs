using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;

namespace ScriptFoundry.Tests.Helpers;

internal static class DelegateIdentityTestHelpers
{
    public static Type CreateCounterfeitFuncType(string metadataName)
    {
        var assemblyName = new AssemblyName($"ScriptFoundry.DelegateIdentity.{Guid.NewGuid():N}");
        var assembly = AssemblyBuilder.DefineDynamicAssembly(assemblyName, AssemblyBuilderAccess.RunAndCollect);
        var module = assembly.DefineDynamicModule(assemblyName.Name!);
        var builder = module.DefineType(metadataName, TypeAttributes.Public | TypeAttributes.Sealed, typeof(MulticastDelegate));
        var resultType = builder.DefineGenericParameters("TResult")[0];

        var constructor = builder.DefineConstructor(
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.RTSpecialName,
            CallingConventions.Standard, [typeof(object), typeof(IntPtr)]);
        constructor.SetImplementationFlags(MethodImplAttributes.Runtime | MethodImplAttributes.Managed);

        var invoke = builder.DefineMethod("Invoke",
            MethodAttributes.Public | MethodAttributes.HideBySig | MethodAttributes.NewSlot | MethodAttributes.Virtual,
            resultType, Type.EmptyTypes);
        invoke.SetImplementationFlags(MethodImplAttributes.Runtime | MethodImplAttributes.Managed);

        return builder.CreateType()!.MakeGenericType(typeof(int));
    }

    public static TheoryData<Type> CreateRuntimeFuncCases()
    {
        var cases = new TheoryData<Type>();
        for (var arity = 1; arity <= Configuration.TestConfiguration.MaximumFuncGenericArguments; arity++)
        {
            var arguments = Enumerable.Repeat(typeof(int), arity).ToArray();
            cases.Add(Expression.GetFuncType(arguments));
        }

        return cases;
    }

    public static object? CompileAndInvokeIntegerFunc(this SafeCompiler compiler, Type delegateType, string source)
    {
        var compile = typeof(SafeCompiler).GetMethods().Single(IsSingleSourceCompileMethod);
        using var compiled = (IDisposable)compile.MakeGenericMethod(delegateType).Invoke(compiler, [source])!;
        var function = (Delegate)compiled.GetType().GetProperty("Function")!.GetValue(compiled)!;
        var argumentCount = delegateType.GetGenericArguments().Length - 1;
        var arguments = Enumerable.Repeat<object>(0, argumentCount).ToArray();

        return function.DynamicInvoke(arguments);
    }

    private static bool IsSingleSourceCompileMethod(MethodInfo method)
    {
        var parameters = method.GetParameters();
        return method.Name == nameof(SafeCompiler.Compile) && method.IsGenericMethodDefinition &&
            parameters.Length == 1 && parameters[0].ParameterType == typeof(string);
    }
}
