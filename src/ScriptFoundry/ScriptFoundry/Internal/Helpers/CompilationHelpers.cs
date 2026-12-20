using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ScriptFoundry;

internal static class CompilationHelpers
{
    private static readonly ConditionalWeakTable<Assembly, PortableExecutableReference> _metadata = new();

    public static void RegisterAssemblyMetadata(this Assembly assembly, byte[] image)
    {
        _metadata.GetValue(assembly, _ => MetadataReference.CreateFromImage(image));
    }

    public static void UnregisterAssemblyMetadata(this Assembly assembly)
    {
        _metadata.Remove(assembly);
    }

    public static bool HasRegisteredAssemblyMetadata(this Assembly assembly)
    {
        return _metadata.TryGetValue(assembly, out _);
    }

    public static ScriptSource ToBlockBody(this ScriptSource body, ScriptSignature signature)
    {
        var expression = SyntaxFactory.ParseExpression(body.Value);
        var isExpressionBody = !expression.ContainsDiagnostics && expression.ToFullString().Trim() == body.Value.Trim();
        if (!isExpressionBody)
        {
            return new ScriptSource("{\n" + body.Value + "\n}");
        }

        var returnsNoValue = signature.ReturnType == typeof(Task) || signature.ReturnType == typeof(ValueTask);
        StatementSyntax statement = returnsNoValue
            ? SyntaxFactory.ExpressionStatement(expression.WithoutTrivia())
            : SyntaxFactory.ReturnStatement(expression.WithoutTrivia());
        return new ScriptSource(SyntaxFactory.Block(statement).NormalizeWhitespace().ToFullString());
    }

    public static SyntaxTree ParseScriptBody(this ScriptSource body, ScriptSignature signature, bool alreadyBlock, CancellationToken cancellationToken)
    {
        var scriptBody = alreadyBlock ? body : body.ToBlockBody(signature);
        var source = scriptBody.WrapScript(signature, asMemberOfReceiver: !alreadyBlock);

        return CSharpSyntaxTree.ParseText(source.Value, CompilerConfiguration.ParseOptions, cancellationToken: cancellationToken);
    }

    public static ScriptSource GenerateNormalizedScript(this ScriptSource body, ScriptSignature signature, CancellationToken cancellationToken)
    {
        var tree = body.ParseScriptBody(signature, alreadyBlock: true, cancellationToken);

        return new ScriptSource(tree.GetRoot(cancellationToken).NormalizeWhitespace().ToFullString());
    }

    public static ScriptId CreateScriptId<TDelegate>(this ScriptSource source) where TDelegate : Delegate
    {
        var input = typeof(TDelegate).AssemblyQualifiedName + "\n" + source.Value;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));

        return new ScriptId(Convert.ToHexString(hash));
    }

    public static CSharpCompilation CreateCompilation(this SyntaxTree tree, IEnumerable<Assembly> assemblies, string name)
    {
        return new[]
        {
            tree
        }.CreateCompilation(assemblies, name);
    }

    public static CSharpCompilation CreateCompilation(this IEnumerable<SyntaxTree> trees, IEnumerable<Assembly> assemblies, string name)
    {
        var references = MetadataReferenceHelpers.MetadataReferencesFor(assemblies, GetAssemblyMetadata);

        return CSharpCompilation.Create(name, trees, references, CompilerConfiguration.CompilationOptions);
    }

    public static byte[] CompileImage(this ScriptSource source, ScriptId scriptId, IEnumerable<Assembly> assemblies, CancellationToken cancellationToken)
    {
        var tree = CSharpSyntaxTree.ParseText(source.Value, CompilerConfiguration.ParseOptions, cancellationToken: cancellationToken);
        var compilation = tree.CreateCompilation(assemblies, CompilerConfiguration.AssemblyNamePrefix + scriptId.Value);

        return compilation.EmitImage(cancellationToken);
    }

    public static byte[] EmitImage(this CSharpCompilation compilation, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream();
        var emitted = compilation.Emit(stream, cancellationToken: cancellationToken);

        if (!emitted.Success)
        {
            throw ScriptFoundryException.CompilationFailed(emitted.Diagnostics.ToCompilationDiagnostics());
        }

        return stream.ToArray();
    }

    private static PortableExecutableReference GetAssemblyMetadata(Assembly assembly)
    {
        return _metadata.GetValue(assembly, static value => MetadataReferenceHelpers.MemoryMappedReferenceAt(value.Location));
    }
}
