using System.Globalization;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis;

namespace ScriptFoundry;

internal static class CodeGenerationHelpers
{
    public static string ToScriptTypeName(this Type type)
    {
        if (type == typeof(void))
        {
            return "void";
        }

        var name = new ScriptIdentifier(type.Name.Split('`')[0]).Escaped;
        var arguments = type.IsGenericType ? type.GetGenericArguments() : Type.EmptyTypes;
        var inheritedArguments = type.DeclaringType?.GetGenericArguments().Length ?? 0;
        var prefix = type.GetTypeNamePrefix(arguments, inheritedArguments);
        var ownArguments = arguments.Skip(inheritedArguments).Select(ToScriptTypeName).ToArray();
        var suffix = ownArguments.Length == 0 ? string.Empty : "<" + string.Join(",", ownArguments) + ">";

        return prefix + name + suffix;
    }

    public static string ToScriptTypeNameClosedOver(this Type genericTypeDefinition, string typeArgumentName)
    {
        var name = new ScriptIdentifier(genericTypeDefinition.Name.Split('`')[0]).Escaped;

        return genericTypeDefinition.GetTypeNamePrefix(Type.EmptyTypes, 0) + name + "<" + typeArgumentName + ">";
    }

    public static string ToAllowedTypeName(this Type type, ITypeRegistry types)
    {
        ScriptCompilationException.ThrowIfTypeIsNotAllowed(types, type);

        return type.ToScriptTypeName();
    }

    public static ScriptSource WrapScript(this ScriptSource body, ScriptSignature signature, bool asMemberOfReceiver)
    {
        var asyncModifier = signature.IsAsync ? "async " : string.Empty;
        var returnType = signature.ReturnType.ToScriptTypeName();
        if (asMemberOfReceiver && signature.ReceiverInScope is { } receiver)
        {
            var remainingParameters = string.Join(",", signature.Parameters.Skip(1).Select(ToParameterDeclaration));
            return new ScriptSource("using System; using System.Threading; using System.Threading.Tasks; " + signature.TypeAliasesSource + " namespace " + CompilerConfiguration.GeneratedNamespace + " { public sealed class " + CompilerConfiguration.GeneratedClass + " : " + receiver.Type.ToScriptTypeName() + " { public " + asyncModifier + returnType + " " + CompilerConfiguration.EntryPoint + "(" + remainingParameters + ")\n" + body.Value + "\n} }");
        }

        var parameters = string.Join(",", signature.Parameters.Select(ToParameterDeclaration));

        return new ScriptSource("using System; using System.Threading; using System.Threading.Tasks; " + signature.TypeAliasesSource + " namespace " + CompilerConfiguration.GeneratedNamespace + " { public static class " + CompilerConfiguration.GeneratedClass + " { public static " + asyncModifier + returnType + " " + CompilerConfiguration.EntryPoint + "(" + parameters + ")\n" + body.Value + "\n} }");
    }

    public static string ToScriptLiteral(this ConstantNode constant)
    {
        if (constant.Value == null)
        {
            var isNonNullableValueType = constant.Type.IsValueType && Nullable.GetUnderlyingType(constant.Type) == null;
            return isNonNullableValueType ? "default(" + constant.Type.ToScriptTypeName() + ")" : "null";
        }

        if (Nullable.GetUnderlyingType(constant.Type) is { } underlyingType)
        {
            return "((" + constant.Type.ToScriptTypeName() + ")(" + new ConstantNode(constant.Value, underlyingType).ToScriptLiteral() + "))";
        }

        var isEnumMember = constant.Type.IsEnum && constant.Value.GetType() == Enum.GetUnderlyingType(constant.Type);
        if (isEnumMember)
        {
            return "((" + constant.Type.ToScriptTypeName() + ")(" + new ConstantNode(constant.Value, constant.Value.GetType()).ToScriptLiteral() + "))";
        }

        var hasMismatchedType = constant.Value.GetType() != constant.Type;
        if (hasMismatchedType)
        {
            throw ScriptFoundryException.ConstantTypeMismatch();
        }

        return constant.Value switch
        {
            string value => SymbolDisplay.FormatLiteral(value, true),
            char value => SymbolDisplay.FormatLiteral(value, true),
            bool value => value ? "true" : "false",
            int value => value.ToString(CultureInfo.InvariantCulture),
            uint value => value.ToString(CultureInfo.InvariantCulture) + "U",
            long value => value.ToString(CultureInfo.InvariantCulture) + "L",
            ulong value => value.ToString(CultureInfo.InvariantCulture) + "UL",
            float value when float.IsFinite(value) => value.ToString("R", CultureInfo.InvariantCulture) + "F",
            float value => "float." + NonFiniteMemberName(value),
            double value when double.IsFinite(value) => value.ToString("R", CultureInfo.InvariantCulture) + "D",
            double value => "double." + NonFiniteMemberName(value),
            decimal value => value.ToString(CultureInfo.InvariantCulture) + "M",
            byte or sbyte or short or ushort => "((" + constant.Type.ToScriptTypeName() + ")(" + Convert.ToString(constant.Value, CultureInfo.InvariantCulture) + "))",
            _ => throw ScriptFoundryException.UnsupportedConstant()
        };
    }

    private static string NonFiniteMemberName(double value)
    {
        if (double.IsNaN(value))
        {
            return nameof(double.NaN);
        }

        return double.IsPositiveInfinity(value) ? nameof(double.PositiveInfinity) : nameof(double.NegativeInfinity);
    }

    private static string GetTypeNamePrefix(this Type type, Type[] arguments, int inheritedArguments)
    {
        if (type.DeclaringType is { } declaringType)
        {
            var parentType = declaringType.IsGenericTypeDefinition ? declaringType.MakeGenericType(arguments.Take(inheritedArguments).ToArray()) : declaringType;

            return parentType.ToScriptTypeName() + ".";
        }

        var namespacePrefix = string.IsNullOrEmpty(type.Namespace) ? string.Empty : type.Namespace + ".";

        return "global::" + namespacePrefix;
    }

    private static string ToParameterDeclaration(ScriptParameter parameter)
    {
        return parameter.Type.ToScriptTypeName() + " " + new ScriptIdentifier(parameter.Name).Escaped;
    }
}
