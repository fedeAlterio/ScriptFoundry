namespace ScriptFoundry;

public partial class ScriptFoundryException
{
    internal static InvalidDataException InvalidScriptPackage()
    {
        return new InvalidDataException("The script package is corrupted or was written by an incompatible version.");
    }

    internal static InvalidDataException PackageNeedsWhatTheHostNoLongerOffers(Exception missingReference)
    {
        return new InvalidDataException("The script package was compiled against host types or members that no longer exist.", missingReference);
    }

    internal static ArgumentException PackageSchemasMustComeFromOneCreation()
    {
        return new ArgumentException("A script package needs schemas created together by one ScriptContextSchema.CreateMany call.");
    }

    internal static ArgumentException PackagedTypeOutsideThePackage(Type type)
    {
        return new ArgumentException($"{type.FullName} belongs to a generated assembly that is not part of the package.");
    }

    internal static KeyNotFoundException MissingPackagedScript(string scriptName)
    {
        return new KeyNotFoundException($"The script package has no script named {scriptName}.");
    }
}
