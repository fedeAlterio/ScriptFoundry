using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ScriptFoundry;

internal sealed record BatchScript(ScriptDefinition Definition, ScriptSignature Signature, SyntaxTree Tree, BlockSyntax Body, ScriptIdentifier ClassName, ScriptAnalysis? Analysis = null);

internal readonly record struct BatchSyntax(SyntaxTree Tree, BlockSyntax Body);

internal sealed record BatchCompilationMetadata(ScriptId Id, ScriptSource GeneratedSource, IReadOnlyDictionary<string, ScriptAnalysis> Analyses, PackagedBatch Package);

internal sealed record PackagedBatch(byte[] Image, IReadOnlyList<PackagedScript> Scripts);

internal sealed record PackagedScript(string Name, string ClassName, Type DelegateType);

internal readonly record struct BatchScriptIdentity(string Name, string? DelegateType);
