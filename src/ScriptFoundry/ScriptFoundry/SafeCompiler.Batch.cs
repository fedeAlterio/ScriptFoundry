using System.Globalization;
using System.Reflection;
using Microsoft.CodeAnalysis.CSharp;

namespace ScriptFoundry;

public sealed partial class SafeCompiler
{
    public CompiledScriptBatch CompileBatch(IEnumerable<ScriptDefinition> scripts, CancellationToken cancellationToken = default)
    {
        var prepared = ValidateAndParseBatchScripts(scripts, cancellationToken);
        var signatures = prepared.Select(script => script.Signature);
        var assemblies = _dependencies.CollectScriptAssemblies(signatures, _types);
        var generated = GenerateBatchSources(prepared, assemblies, cancellationToken);
        var source = generated.CombineGeneratedSources(cancellationToken);
        var id = source.CreateBatchId(generated);
        var compilation = ValidateGeneratedBatch(generated, assemblies, id, cancellationToken);
        var image = GetOrCompileBatchImage(id, compilation, cancellationToken);
        var metadata = generated.CreateBatchMetadata(id, source, image);

        cancellationToken.ThrowIfCancellationRequested();

        return image.LoadCompiledBatch(assemblies, generated, metadata, cancellationToken);
    }

    private IReadOnlyList<BatchScript> ValidateAndParseBatchScripts(IEnumerable<ScriptDefinition> scripts, CancellationToken cancellationToken)
    {
        ScriptFoundryException.ThrowIfNull(scripts);
        cancellationToken.ThrowIfCancellationRequested();

        var result = new List<BatchScript>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        long sourceLength = 0;

        foreach (var definition in scripts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ScriptFoundryException.ThrowIfNull(definition);
            ScriptFoundryException.ThrowIfScriptNameIsDuplicate(names.Add(definition.Name), definition.Name);
            sourceLength += definition.Source.Length;
            ScriptFoundryException.ThrowIfBatchLimitsAreExceeded(result.Count + 1, sourceLength, _options);
            var script = PrepareBatchScript(definition, result.Count, cancellationToken);
            result.Add(script);
        }

        ScriptFoundryException.ThrowIfBatchIsEmpty(result.Count);

        return result.AsReadOnly();
    }

    private BatchScript PrepareBatchScript(ScriptDefinition definition, int index, CancellationToken cancellationToken)
    {
        try
        {
            ScriptCompilationException.ThrowIfSourceIsTooLong(definition.Source, _options.MaxSourceLength);
            var signature = _types.CreateScriptSignature(definition.DelegateType, definition.ParameterNames.ToArray()) with
            {
                TypeAliasesSource = _typeAliasesSource,
                FirstParameterMembersAreInScope = definition.FirstParameterMembersAreInScope
            };
            ScriptFoundryException.ThrowIfReceiverInScopeIsMissing(signature);
            var source = new ScriptSource(definition.Source);
            var className = new ScriptIdentifier(CompilerConfiguration.BatchClassPrefix + index.ToString(CultureInfo.InvariantCulture));
            var syntax = source.PrepareBatchSyntax(signature, className, _options, alreadyBlock: false, cancellationToken);

            return new BatchScript(definition, signature, syntax.Tree, syntax.Body, className);
        }
        catch (ScriptCompilationException exception)
        {
            throw ScriptFoundryException.BatchScriptFailed(definition.Name, exception);
        }
    }

    private IReadOnlyList<BatchScript> GenerateBatchSources(IReadOnlyList<BatchScript> scripts, Assembly[] assemblies,
        CancellationToken cancellationToken)
    {
        var trees = scripts.Select(script => script.Tree);
        var compilation = trees.CreateCompilation(assemblies, CompilerConfiguration.AnalysisAssemblyName);
        var diagnostics = compilation.ReadBatchDiagnostics(scripts, cancellationToken, generated: false);
        var generated = new List<BatchScript>();

        foreach (var script in scripts)
        {
            var analysis = AnalyzeOriginalBatchScript(script, compilation, assemblies, diagnostics[script.Definition.Name], cancellationToken);
            generated.Add(GenerateBatchScript(script, analysis, cancellationToken));
        }

        return generated.AsReadOnly();
    }

    private ScriptAnalysis AnalyzeOriginalBatchScript(BatchScript script, CSharpCompilation compilation, Assembly[] assemblies,
        CompilationDiagnostics diagnostics, CancellationToken cancellationToken)
    {
        var scriptAnalyzer = ValidateBatchScriptOperations(script, compilation, assemblies, cancellationToken);
        try
        {
            var ast = scriptAnalyzer.BuildBlock(script.Body);

            return new ScriptAnalysis(ast, script.Signature.Parameters, script.Signature.ReturnType, script.Signature.IsAsync, diagnostics);
        }
        catch (ScriptCompilationException exception)
        {
            throw ScriptFoundryException.BatchScriptFailed(script.Definition.Name, exception);
        }
    }

    private BatchScript GenerateBatchScript(BatchScript script, ScriptAnalysis analysis, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (body, generatedBodyOptions) = GenerateValidatedBody(analysis.Ast, script.Signature);
            var syntax = body.PrepareBatchSyntax(script.Signature, script.ClassName, generatedBodyOptions, alreadyBlock: true, cancellationToken);

            return script with
            {
                Tree = syntax.Tree,
                Body = syntax.Body,
                Analysis = analysis
            };
        }
        catch (ScriptCompilationException exception)
        {
            throw ScriptFoundryException.BatchScriptFailed(script.Definition.Name, exception);
        }
    }

    private ScriptSemanticAnalyzer ValidateBatchScriptOperations(BatchScript script, CSharpCompilation compilation, Assembly[] assemblies,
        CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var model = compilation.GetSemanticModel(script.Tree);
            var scriptAnalyzer = new ScriptSemanticAnalyzer(model, new SymbolResolver(assemblies), _types, _methods, _properties, script.Signature.ReceiverInScope);
            scriptAnalyzer.ValidateOperations(model.GetOperation(script.Body, cancellationToken)!);

            return scriptAnalyzer;
        }
        catch (ScriptCompilationException exception)
        {
            throw ScriptFoundryException.BatchScriptFailed(script.Definition.Name, exception);
        }
    }

    private CSharpCompilation ValidateGeneratedBatch(IReadOnlyList<BatchScript> scripts, Assembly[] assemblies, ScriptId id,
        CancellationToken cancellationToken)
    {
        var trees = scripts.Select(script => script.Tree);
        var compilation = trees.CreateCompilation(assemblies, CompilerConfiguration.AssemblyNamePrefix + id.Value);
        foreach (var script in scripts)
        {
            _ = ValidateBatchScriptOperations(script, compilation, assemblies, cancellationToken);
        }

        return compilation;
    }

    private byte[] GetOrCompileBatchImage(ScriptId id, CSharpCompilation compilation, CancellationToken cancellationToken)
    {
        var cachedImage = _cache.Find(id);
        if (cachedImage != null)
        {
            return cachedImage;
        }

        var image = compilation.EmitImage(cancellationToken);
        _cache.Store(id, image);

        return image;
    }
}
