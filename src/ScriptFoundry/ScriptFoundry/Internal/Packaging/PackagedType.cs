namespace ScriptFoundry;

internal abstract record PackagedType;

internal sealed record TypeOutsideThePackage(string AssemblyQualifiedName) : PackagedType;

internal sealed record TypeOfThePackageSchemas(string FullName) : PackagedType;

internal sealed record ConstructedGenericType(PackagedType Definition, IReadOnlyList<PackagedType> Arguments) : PackagedType;
