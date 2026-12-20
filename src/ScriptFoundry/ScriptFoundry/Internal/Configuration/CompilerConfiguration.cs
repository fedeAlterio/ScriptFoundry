using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis;

namespace ScriptFoundry;

internal static class CompilerConfiguration
{
    internal const int MaximumAstDepth = 256;
    internal const int MaximumLocalFunctionCallDepth = 1_024;
    internal const string ReservedIdentifierPrefix = "__scriptFoundry";
    internal const string ExecutedStepsVariable = ReservedIdentifierPrefix + "ExecutedSteps";
    internal const string LocalFunctionCallDepthParameter = ReservedIdentifierPrefix + "CallDepth";
    internal const int GeneratedSourceExpansionFactor = 8;
    internal const int SyntaxNodeExpansionFactor = 8;
    internal const int WrapperSyntaxDepth = 12;
    internal const int StepBudgetWrapperDepth = 12;
    internal const int StepBudgetWrapperNodes = 32;
    internal const int MaximumAssembliesLoadedAlongsideTheSchemas = 256;
    internal const int OriginalSourceLineOffset = 2;
    internal const int GeneratedSourceLineOffset = 1;
    internal const string PlatformAssembliesKey = "TRUSTED_PLATFORM_ASSEMBLIES";
    internal const string AnalysisAssemblyName = "ScriptFoundry_Analysis";
    internal const string AssemblyNamePrefix = "ScriptFoundry_";
    internal const string GeneratedNamespace = "ScriptFoundryGenerated";
    internal const string GeneratedClass = "Script";
    internal const string EntryPoint = "Execute";
    internal const string BatchClassPrefix = "BatchScript_";
    internal const string BatchIdentityPrefix = "ScriptFoundry.Batch";

    internal static CSharpParseOptions ParseOptions { get; } = new(LanguageVersion.CSharp12);

    internal static CSharpCompilationOptions CompilationOptions { get; } = new(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Release, allowUnsafe: false, deterministic: true);
}
