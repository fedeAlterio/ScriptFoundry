using System.Buffers.Binary;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;

namespace ScriptFoundry;

internal static class JitOptimizationHelpers
{
    private const int ImplementationFlagsOffsetInMethodRow = 4;

    public static byte[] WithEveryMethodCompiledWithoutJitOptimizations(this byte[] image)
    {
        var patchedImage = (byte[])image.Clone();
        using var peReader = new PEReader(ImmutableCollectionsMarshal.AsImmutableArray(image));
        var metadata = peReader.GetMetadataReader();
        var methodTableStart = peReader.PEHeaders.MetadataStartOffset + metadata.GetTableMetadataOffset(TableIndex.MethodDef);
        var methodRowSize = metadata.GetTableRowSize(TableIndex.MethodDef);
        var methodCount = metadata.GetTableRowCount(TableIndex.MethodDef);
        for (var row = 0; row < methodCount; row++)
        {
            var flags = patchedImage.AsSpan(methodTableStart + row * methodRowSize + ImplementationFlagsOffsetInMethodRow, sizeof(ushort));
            BinaryPrimitives.WriteUInt16LittleEndian(flags, WithoutJitOptimizations((MethodImplAttributes)BinaryPrimitives.ReadUInt16LittleEndian(flags)));
        }

        return patchedImage;
    }

    private static ushort WithoutJitOptimizations(MethodImplAttributes flags)
    {
        return (ushort)((flags | MethodImplAttributes.NoOptimization) & ~MethodImplAttributes.AggressiveOptimization);
    }
}
