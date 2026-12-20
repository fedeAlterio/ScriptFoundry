using System.Reflection;
using System.Runtime.Loader;

namespace ScriptFoundry;

internal sealed class ScriptLoadContext : AssemblyLoadContext
{
    private readonly Assembly[] _dependencies;

    public ScriptLoadContext(Assembly[] dependencies) : base(isCollectible: true)
    {
        _dependencies = dependencies;
    }

    public Assembly LoadImageCompiledWithoutJitOptimizations(byte[] image)
    {
        using var stream = new MemoryStream(image.WithEveryMethodCompiledWithoutJitOptimizations(), writable: false);
        return LoadFromStream(stream);
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        return _dependencies.FindMatchingAssembly(assemblyName);
    }
}
