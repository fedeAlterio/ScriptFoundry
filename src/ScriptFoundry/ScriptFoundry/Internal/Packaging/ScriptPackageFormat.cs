using System.Reflection;
using System.Text;

namespace ScriptFoundry;

internal static class ScriptPackageFormat
{
    private const int Magic = 0x4B504653;
    private const int Version = 1;
    private const byte OutsideThePackage = 0;
    private const byte OfThePackageSchemas = 1;
    private const byte ConstructedGeneric = 2;

    public static byte[] Write(byte[] schemaImage, PackagedBatch batch, Assembly schemaAssembly)
    {
        using var output = new MemoryStream();
        using (var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(Magic);
            writer.Write(Version);
            WriteBytes(writer, schemaImage);
            WriteBytes(writer, batch.Image);
            writer.Write(batch.Scripts.Count);
            foreach (var script in batch.Scripts)
            {
                writer.Write(script.Name);
                writer.Write(script.ClassName);
                WriteType(writer, ScriptPackageExportHelpers.Describe(script.DelegateType, schemaAssembly));
            }
        }

        return output.ToArray();
    }

    public static ScriptPackageContents Read(byte[] package)
    {
        using var reader = new BinaryReader(new MemoryStream(package, writable: false), Encoding.UTF8);
        if (reader.ReadInt32() != Magic || reader.ReadInt32() != Version)
        {
            throw ScriptFoundryException.InvalidScriptPackage();
        }

        var schemaImage = ReadBytes(reader);
        var batchImage = ReadBytes(reader);
        var scripts = new PackagedScriptEntry[reader.ReadInt32()];
        for (var index = 0; index < scripts.Length; index++)
        {
            scripts[index] = new PackagedScriptEntry(reader.ReadString(), reader.ReadString(), ReadType(reader));
        }

        return new ScriptPackageContents(schemaImage, batchImage, scripts);
    }

    private static void WriteBytes(BinaryWriter writer, byte[] bytes)
    {
        writer.Write(bytes.Length);
        writer.Write(bytes);
    }

    private static byte[] ReadBytes(BinaryReader reader)
    {
        return reader.ReadBytes(reader.ReadInt32());
    }

    private static void WriteType(BinaryWriter writer, PackagedType type)
    {
        switch (type)
        {
            case TypeOutsideThePackage outside:
                writer.Write(OutsideThePackage);
                writer.Write(outside.AssemblyQualifiedName);
                break;
            case TypeOfThePackageSchemas schema:
                writer.Write(OfThePackageSchemas);
                writer.Write(schema.FullName);
                break;
            case ConstructedGenericType generic:
                writer.Write(ConstructedGeneric);
                WriteType(writer, generic.Definition);
                writer.Write(generic.Arguments.Count);
                foreach (var argument in generic.Arguments)
                {
                    WriteType(writer, argument);
                }

                break;
        }
    }

    private static PackagedType ReadType(BinaryReader reader)
    {
        return reader.ReadByte() switch
        {
            OutsideThePackage => new TypeOutsideThePackage(reader.ReadString()),
            OfThePackageSchemas => new TypeOfThePackageSchemas(reader.ReadString()),
            ConstructedGeneric => ReadConstructedGenericType(reader),
            _ => throw ScriptFoundryException.InvalidScriptPackage()
        };
    }

    private static ConstructedGenericType ReadConstructedGenericType(BinaryReader reader)
    {
        var definition = ReadType(reader);
        var arguments = new PackagedType[reader.ReadInt32()];
        for (var index = 0; index < arguments.Length; index++)
        {
            arguments[index] = ReadType(reader);
        }

        return new ConstructedGenericType(definition, arguments);
    }
}
