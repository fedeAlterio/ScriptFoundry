using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace ScriptFoundry;

internal static class ScriptPackageCompatibilityHelpers
{
    public static void RejectReferencesTheHostNoLongerOffers(this Assembly loadedAssembly, byte[] image)
    {
        using var portableExecutable = new PEReader(new MemoryStream(image, writable: false));
        var metadata = portableExecutable.GetMetadataReader();
        var module = loadedAssembly.ManifestModule;
        foreach (var type in metadata.TypeReferences)
        {
            RejectReferenceTheHostNoLongerOffers(() => module.ResolveType(MetadataTokens.GetToken(type)));
        }

        foreach (var member in metadata.MemberReferences)
        {
            RejectReferenceTheHostNoLongerOffers(() => module.ResolveMember(MetadataTokens.GetToken(member)));
        }
    }

    private static void RejectReferenceTheHostNoLongerOffers(Action resolveReference)
    {
        try
        {
            resolveReference();
        }
        catch (Exception exception) when (exception is MissingMemberException or TypeLoadException or FileNotFoundException or FileLoadException)
        {
            throw ScriptFoundryException.PackageNeedsWhatTheHostNoLongerOffers(exception);
        }
        catch (ArgumentException)
        {
            return;
        }
    }
}
