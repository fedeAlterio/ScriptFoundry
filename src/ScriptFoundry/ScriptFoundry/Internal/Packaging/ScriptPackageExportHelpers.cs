using System.Reflection;

namespace ScriptFoundry;

internal static class ScriptPackageExportHelpers
{
    public static Assembly TheOneAssemblyOf(IReadOnlyList<ScriptContextSchema> schemas)
    {
        var assemblies = schemas.Select(schema => schema.Assembly).Distinct().ToArray();
        return assemblies is [var assembly] ? assembly : throw ScriptFoundryException.PackageSchemasMustComeFromOneCreation();
    }

    public static PackagedType Describe(Type type, Assembly schemaAssembly)
    {
        if (type.IsConstructedGenericType)
        {
            return new ConstructedGenericType(Describe(type.GetGenericTypeDefinition(), schemaAssembly), [.. type.GetGenericArguments().Select(argument => Describe(argument, schemaAssembly))]);
        }

        if (type.Assembly == schemaAssembly)
        {
            return new TypeOfThePackageSchemas(type.FullName!);
        }

        return type.Assembly.IsCollectible
            ? throw ScriptFoundryException.PackagedTypeOutsideThePackage(type)
            : new TypeOutsideThePackage(type.AssemblyQualifiedName!);
    }
}
