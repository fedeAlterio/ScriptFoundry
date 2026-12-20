using System.Reflection;
using Microsoft.CodeAnalysis.CSharp;

namespace ScriptFoundry;

public sealed partial class SafeCompiler : ISafeCompiler
{
    private readonly ITypeRegistry _types;
    private readonly IMethodRegistry _methods;
    private readonly IPropertyRegistry _properties;
    private readonly SafeCompilerOptions _options;
    private readonly Assembly[] _dependencies;
    private readonly string _typeAliasesSource;
    private readonly CompilationImageCache _cache;

    public SafeCompiler(SafeCompilerConfiguration? configuration = null)
    {
        configuration ??= new SafeCompilerConfiguration();
        ScriptFoundryException.ThrowIfConfigurationIsInvalid(configuration);

        _types = configuration.Types;
        _methods = configuration.Methods;
        _properties = configuration.Properties;
        _options = configuration.Options;
        _typeAliasesSource = configuration.TypeAliases.BuildTypeAliasSource() + configuration.ExtensionMethodClasses.BuildExtensionImportSource();
        _dependencies = configuration.Dependencies
            .Concat(configuration.TypeAliases.Values.Select(type => type.Assembly))
            .Concat(configuration.ExtensionMethodClasses.Select(type => type.Assembly))
            .Distinct()
            .ToArray();
        _cache = new CompilationImageCache(_options.CacheCapacity);
    }

    public int CachedCompilationCount => _cache.Count;

    public void ClearCache()
    {
        _cache.Clear();
    }

    public CompiledScript<TDelegate> Compile<TDelegate>(string source) where TDelegate : Delegate
    {
        return Compile<TDelegate>(source, []);
    }

    public CompiledScript<TDelegate> Compile<TDelegate>(string source, params string[] parameterNames) where TDelegate : Delegate
    {
        return Compile<TDelegate>(source, CancellationToken.None, parameterNames);
    }

    public CompiledScript<TDelegate> Compile<TDelegate>(string source, CancellationToken cancellationToken, params string[] parameterNames) where TDelegate : Delegate
    {
        var analysis = Analyze<TDelegate>(source, cancellationToken, parameterNames);

        return CompileAst<TDelegate>(analysis.Ast, source, cancellationToken, parameterNames, analysis.Diagnostics);
    }

    public CompiledScript<TDelegate> Compile<TDelegate>(BlockNode ast, params string[] parameterNames) where TDelegate : Delegate
    {
        return CompileAst<TDelegate>(ast, string.Empty, CancellationToken.None, parameterNames);
    }

    public ScriptAnalysis Analyze<TDelegate>(string source, params string[] parameterNames) where TDelegate : Delegate
    {
        return Analyze<TDelegate>(source, CancellationToken.None, parameterNames);
    }

    public ScriptAnalysis Analyze<TDelegate>(string source, CancellationToken cancellationToken, params string[] parameterNames) where TDelegate : Delegate
    {
        ScriptFoundryException.ThrowIfNull(source);
        ScriptCompilationException.ThrowIfSourceIsTooLong(source, _options.MaxSourceLength);

        var signature = _types.CreateScriptSignature<TDelegate>(parameterNames) with { TypeAliasesSource = _typeAliasesSource };
        var assemblies = _dependencies.CollectScriptAssemblies(signature, _types);

        return AnalyzeBody(new ScriptSource(source), signature, assemblies, cancellationToken);
    }

    private CompiledScript<TDelegate> CompileAst<TDelegate>(BlockNode ast, string source, CancellationToken cancellationToken, string[] names, CompilationDiagnostics? originalDiagnostics = null) where TDelegate : Delegate
    {
        ScriptFoundryException.ThrowIfNull(ast);
        cancellationToken.ThrowIfCancellationRequested();

        var signature = _types.CreateScriptSignature<TDelegate>(names) with { TypeAliasesSource = _typeAliasesSource };
        var (body, generatedBodyOptions) = GenerateValidatedBody(ast, signature);
        var assemblies = _dependencies.CollectScriptAssemblies(signature, _types);

        // Rebind generated code before consulting the IL cache, including for caller-provided ASTs.
        var analysis = AnalyzeBody(body, signature, assemblies, cancellationToken, alreadyBlock: true, generatedBodyOptions);
        analysis = analysis.PreserveOriginalDiagnostics(originalDiagnostics);
        var generatedSource = body.GenerateNormalizedScript(signature, cancellationToken);
        var scriptId = generatedSource.CreateScriptId<TDelegate>();
        var image = GetOrCompileImage(scriptId, generatedSource, assemblies, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        return image.LoadCompiledScript<TDelegate>(assemblies, source, generatedSource.Value, scriptId.Value, analysis);
    }

    private (ScriptSource Body, SafeCompilerOptions GeneratedBodyOptions) GenerateValidatedBody(BlockNode ast, ScriptSignature signature)
    {
        var generator = new CodeGenerator(_types, _methods, _properties, _options, ScriptCodeOrigin.Caller);
        var body = new ScriptSource(generator.Generate(ast, signature.ReturnType, signature.IsAsync));
        ScriptCompilationException.ThrowIfGeneratedSourceIsTooLong(body.Value, _options);
        var generatedBodyOptions = _options with
        {
            MaxAstDepth = _options.MaxAstDepth + generator.DeepestStepBudgetNesting * CompilerConfiguration.StepBudgetWrapperDepth,
            MaxAstNodes = _options.MaxAstNodes + generator.StepBudgetCount * CompilerConfiguration.StepBudgetWrapperNodes
        };

        return (body, generatedBodyOptions);
    }

    private byte[] GetOrCompileImage(ScriptId scriptId, ScriptSource generatedSource, Assembly[] assemblies, CancellationToken cancellationToken)
    {
        var cachedImage = _cache.Find(scriptId);

        if (cachedImage != null)
        {
            return cachedImage;
        }

        var image = generatedSource.CompileImage(scriptId, assemblies, cancellationToken);
        _cache.Store(scriptId, image);

        return image;
    }

    private ScriptAnalysis AnalyzeBody(ScriptSource body, ScriptSignature signature, Assembly[] assemblies, CancellationToken cancellationToken, bool alreadyBlock = false, SafeCompilerOptions? generatedBodyOptions = null)
    {
        var options = generatedBodyOptions ?? _options;
        cancellationToken.ThrowIfCancellationRequested();

        var tree = body.ParseScriptBody(signature, alreadyBlock, cancellationToken);
        var root = tree.GetCompilationUnitRoot(cancellationToken);
        ScriptCompilationException.ThrowIfSyntaxIsUnsafe(root, options);

        var block = root.GetScriptBody();
        var compilation = tree.CreateCompilation(assemblies, CompilerConfiguration.AnalysisAssemblyName);
        var lineOffset = alreadyBlock ? CompilerConfiguration.GeneratedSourceLineOffset : CompilerConfiguration.OriginalSourceLineOffset;
        var diagnostics = compilation.GetDiagnostics(cancellationToken).ToCompilationDiagnostics(lineOffset);
        ScriptCompilationException.ThrowIfCompilationFailed(diagnostics);

        var model = compilation.GetSemanticModel(tree);
        var scriptAnalyzer = new ScriptSemanticAnalyzer(model, new SymbolResolver(assemblies), _types, _methods, _properties, signature.ReceiverInScope);
        scriptAnalyzer.ValidateOperations(model.GetOperation(block, cancellationToken)!);
        var ast = scriptAnalyzer.BuildBlock(block);

        // AST validation applies the same type/member policy and resource limits.
        var origin = alreadyBlock ? ScriptCodeOrigin.Generator : ScriptCodeOrigin.Caller;
        _ = new CodeGenerator(_types, _methods, _properties, options, origin).Generate(ast, signature.ReturnType, signature.IsAsync);

        return new ScriptAnalysis(ast, signature.Parameters, signature.ReturnType, signature.IsAsync, diagnostics);
    }
}
