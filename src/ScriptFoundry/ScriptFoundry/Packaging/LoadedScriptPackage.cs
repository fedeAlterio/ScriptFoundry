using System.Collections.Concurrent;

namespace ScriptFoundry;

public sealed class LoadedScriptPackage : IDisposable
{
    private readonly ConcurrentDictionary<(Type HostDelegate, Type ScriptDelegate), Func<Delegate, Delegate>> _hostInvokerFactories = new();
    private readonly IReadOnlyDictionary<string, Delegate> _functions;
    private ScriptLoadContext? _loadContext;

    internal LoadedScriptPackage(ScriptLoadContext loadContext, IReadOnlyDictionary<string, Delegate> functions)
    {
        _loadContext = loadContext;
        _functions = functions;
    }

    public IEnumerable<string> ScriptNames => _functions.Keys;

    public TDelegate CreateHostInvoker<TDelegate>(string scriptName) where TDelegate : Delegate
    {
        ScriptFoundryException.ThrowIfNull(scriptName);
        var script = _functions.TryGetValue(scriptName, out var function) ? function : throw ScriptFoundryException.MissingPackagedScript(scriptName);
        var createHostInvoker = _hostInvokerFactories.GetOrAdd(
            (typeof(TDelegate), script.GetType()),
            static delegateTypes => ScriptContextSchemaHelpers.CreateHostInvokerFactory(delegateTypes.HostDelegate, delegateTypes.ScriptDelegate, delegateTypes.ScriptDelegate.ContextParameterType()));
        return (TDelegate)createHostInvoker(script);
    }

    public void Dispose()
    {
        Interlocked.Exchange(ref _loadContext, null)?.Unload();
    }
}
