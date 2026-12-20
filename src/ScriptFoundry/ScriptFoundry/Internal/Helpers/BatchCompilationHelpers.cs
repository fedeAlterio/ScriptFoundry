using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ScriptFoundry;

internal static class BatchCompilationHelpers
{
    public static BatchSyntax PrepareBatchSyntax(this ScriptSource source, ScriptSignature signature, ScriptIdentifier name,
        SafeCompilerOptions options, bool alreadyBlock, CancellationToken cancellationToken)
    {
        var tree = source.ParseScriptBody(signature, alreadyBlock, cancellationToken);
        var root = tree.GetCompilationUnitRoot(cancellationToken);
        ScriptCompilationException.ThrowIfSyntaxIsUnsafe(root, options);
        _ = root.GetScriptBody();
        var renamedTree = tree.AssignBatchClassName(name, cancellationToken);

        return new BatchSyntax(renamedTree, renamedTree.GetPreparedBatchBody(cancellationToken));
    }

    public static SyntaxTree AssignBatchClassName(this SyntaxTree tree, ScriptIdentifier name, CancellationToken cancellationToken)
    {
        var root = tree.GetCompilationUnitRoot(cancellationToken);
        var scriptNamespace = (NamespaceDeclarationSyntax)root.Members[0];
        var scriptClass = (ClassDeclarationSyntax)scriptNamespace.Members[0];
        var identifier = SyntaxFactory.Identifier(name.Value)
            .WithTriviaFrom(scriptClass.Identifier);

        var renamedRoot = root.ReplaceNode(scriptClass, scriptClass.WithIdentifier(identifier));

        return CSharpSyntaxTree.Create(renamedRoot, CompilerConfiguration.ParseOptions, path: name.Value + ".cs");
    }

    public static IReadOnlyDictionary<string, CompilationDiagnostics> ReadBatchDiagnostics(this CSharpCompilation compilation,
        IReadOnlyList<BatchScript> scripts, CancellationToken cancellationToken, bool generated)
    {
        var diagnostics = compilation.GetDiagnostics(cancellationToken);
        var diagnosticsByTree = diagnostics
            .Where(diagnostic => diagnostic.Location.SourceTree != null)
            .ToLookup(diagnostic => diagnostic.Location.SourceTree!);

        var lineOffset = generated ? CompilerConfiguration.GeneratedSourceLineOffset : CompilerConfiguration.OriginalSourceLineOffset;
        var result = new Dictionary<string, CompilationDiagnostics>(StringComparer.Ordinal);
        var allItems = new List<ScriptDiagnostic>();

        foreach (var script in scripts)
        {
            var scriptDiagnostics = diagnosticsByTree[script.Tree].ToCompilationDiagnostics(lineOffset);
            result.Add(script.Definition.Name, scriptDiagnostics);
            allItems.AddRange(scriptDiagnostics.Items.Select(item => item with
            {
                Message = $"[{script.Definition.Name}] {item.Message}"
            }));
        }

        var globalDiagnostics = diagnostics
            .Where(diagnostic => diagnostic.Location.SourceTree == null)
            .ToCompilationDiagnostics();

        allItems.AddRange(globalDiagnostics.Items);
        ScriptCompilationException.ThrowIfCompilationFailed(new CompilationDiagnostics(Array.AsReadOnly(allItems.ToArray())));

        return new ReadOnlyDictionary<string, CompilationDiagnostics>(result);
    }

    public static ScriptSource CombineGeneratedSources(this IReadOnlyList<BatchScript> scripts, CancellationToken cancellationToken)
    {
        var roots = scripts
            .Select(script => script.Tree.GetCompilationUnitRoot(cancellationToken))
            .ToArray();

        var members = roots.SelectMany(root => root.Members);
        var combined = SyntaxFactory.CompilationUnit()
            .WithUsings(roots[0].Usings)
            .WithMembers(SyntaxFactory.List(members));

        return new ScriptSource(combined.ToFullString());
    }

    public static ScriptId CreateBatchId(this ScriptSource source, IReadOnlyList<BatchScript> scripts)
    {
        var identities = scripts.Select(script => new BatchScriptIdentity(script.Definition.Name, script.Definition.DelegateType.AssemblyQualifiedName));
        var input = CompilerConfiguration.BatchIdentityPrefix + "\n" + JsonSerializer.Serialize(identities) + "\n" + source.Value;
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));

        return new ScriptId(Convert.ToHexString(hash));
    }

    public static BatchCompilationMetadata CreateBatchMetadata(this IReadOnlyList<BatchScript> scripts, ScriptId id, ScriptSource source, byte[] image)
    {
        var analyses = scripts.ToDictionary(script => script.Definition.Name, script => script.Analysis!, StringComparer.Ordinal);
        var packaged = scripts.Select(script => new PackagedScript(script.Definition.Name, script.ClassName.Value, script.Definition.DelegateType)).ToArray();

        return new BatchCompilationMetadata(id, source, new ReadOnlyDictionary<string, ScriptAnalysis>(analyses), new PackagedBatch(image, packaged));
    }

    private static BlockSyntax GetPreparedBatchBody(this SyntaxTree tree, CancellationToken cancellationToken)
    {
        // Renaming preserves the validated wrapper shape; only attach its body to the new tree.
        var root = tree.GetCompilationUnitRoot(cancellationToken);
        var scriptNamespace = (NamespaceDeclarationSyntax)root.Members[0];
        var scriptClass = (ClassDeclarationSyntax)scriptNamespace.Members[0];
        var method = (MethodDeclarationSyntax)scriptClass.Members[0];

        return method.Body!;
    }
}
