using System.Reflection;
using System.Runtime.Loader;

namespace ScriptFoundry;

internal sealed class LoadedScriptAssembly(Assembly assembly, AssemblyLoadContext context, Action release)
{
    private Action? _release = release;

    public Assembly Assembly { get; } = assembly;

    public AssemblyLoadContext Context { get; } = context;

    public void Release()
    {
        Interlocked.Exchange(ref _release, null)?.Invoke();
    }
}
