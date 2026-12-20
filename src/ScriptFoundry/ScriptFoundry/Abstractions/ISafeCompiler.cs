namespace ScriptFoundry;

public interface ISafeCompiler
{
    CompiledScript<TDelegate> Compile<TDelegate>(string source) where TDelegate : Delegate;

    CompiledScriptBatch CompileBatch(IEnumerable<ScriptDefinition> scripts, CancellationToken cancellationToken = default);
}
