using System.Reflection;

namespace ScriptFoundry;

public static class ScriptPackage
{
    public static byte[] Export(IReadOnlyList<ScriptContextSchema> schemas, CompiledScriptBatch batch)
    {
        ScriptFoundryException.ThrowIfNull(schemas);
        ScriptFoundryException.ThrowIfNull(batch);
        var schemaAssembly = ScriptPackageExportHelpers.TheOneAssemblyOf(schemas);
        return ScriptPackageFormat.Write(schemas[0].AssemblyImage, batch.Package, schemaAssembly);
    }

    public static LoadedScriptPackage Load(byte[] package, IEnumerable<Assembly> dependencies)
    {
        ScriptFoundryException.ThrowIfNull(package);
        ScriptFoundryException.ThrowIfNull(dependencies);
        return ScriptPackageFormat.Read(package).LoadIntoItsOwnContext([.. dependencies]);
    }
}
