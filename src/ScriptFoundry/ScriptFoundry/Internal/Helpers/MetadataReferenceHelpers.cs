using System.Collections.Concurrent;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Microsoft.CodeAnalysis;

namespace ScriptFoundry;

internal static class MetadataReferenceHelpers
{
    private static readonly Lazy<IReadOnlyDictionary<string, string>> _platformPathsByName = new(ReadPlatformPathsByName);
    private static readonly Lazy<string> _frameworkDirectory = new(() => Path.GetDirectoryName(typeof(object).Assembly.Location)!);
    private static readonly ConcurrentDictionary<string, PortableExecutableReference> _platformReferencesByPath = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, string[]> _referencedAssemblyNamesByPath = new(StringComparer.OrdinalIgnoreCase);

    public static PortableExecutableReference MemoryMappedReferenceAt(string path)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        try
        {
            var module = ModuleMetadata.CreateFromStream(stream, PEStreamOptions.Default);
            return AssemblyMetadata.Create(module).GetReference(filePath: path);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    public static IReadOnlyList<MetadataReference> MetadataReferencesFor(IEnumerable<Assembly> dependencies, Func<Assembly, PortableExecutableReference> metadataOfDependency)
    {
        var referencesByName = new Dictionary<string, MetadataReference>(StringComparer.OrdinalIgnoreCase);
        var directReferences = new List<string>();
        foreach (var dependency in dependencies)
        {
            referencesByName[dependency.GetName().Name!] = metadataOfDependency(dependency);
            directReferences.AddRange(dependency.GetReferencedAssemblies().Select(reference => reference.Name!));
        }

        AddDirectReferencesAndTheFrameworkAssembliesTheyNeed(referencesByName, directReferences);
        return [.. referencesByName.Values];
    }

    private static void AddDirectReferencesAndTheFrameworkAssembliesTheyNeed(Dictionary<string, MetadataReference> referencesByName, IEnumerable<string> directReferences)
    {
        var pending = new Stack<string>(directReferences);
        var isDirectReference = new HashSet<string>(directReferences, StringComparer.OrdinalIgnoreCase);
        while (pending.TryPop(out var name))
        {
            if (referencesByName.ContainsKey(name) || !_platformPathsByName.Value.TryGetValue(name, out var path))
            {
                continue;
            }

            var isFramework = IsFrameworkAssembly(path);
            if (!isFramework && !isDirectReference.Contains(name))
            {
                continue;
            }

            referencesByName[name] = PlatformReferenceAt(path);
            if (isFramework)
            {
                foreach (var referenced in ReferencedAssemblyNamesAt(path))
                {
                    pending.Push(referenced);
                }
            }
        }
    }

    private static bool IsFrameworkAssembly(string path)
    {
        return string.Equals(Path.GetDirectoryName(path), _frameworkDirectory.Value, StringComparison.OrdinalIgnoreCase);
    }

    private static PortableExecutableReference PlatformReferenceAt(string path)
    {
        return _platformReferencesByPath.GetOrAdd(path, MemoryMappedReferenceAt);
    }

    private static string[] ReferencedAssemblyNamesAt(string path)
    {
        return _referencedAssemblyNamesByPath.GetOrAdd(path, static value =>
        {
            using var stream = File.OpenRead(value);
            using var reader = new PEReader(stream);
            var metadata = reader.GetMetadataReader();
            return [.. metadata.AssemblyReferences.Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name))];
        });
    }

    private static IReadOnlyDictionary<string, string> ReadPlatformPathsByName()
    {
        var platformPaths = AppContext.GetData(CompilerConfiguration.PlatformAssembliesKey) as string ?? throw ScriptFoundryException.MissingPlatformMetadata();
        var pathsByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in platformPaths.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            pathsByName.TryAdd(Path.GetFileNameWithoutExtension(path), path);
        }

        return pathsByName;
    }
}
