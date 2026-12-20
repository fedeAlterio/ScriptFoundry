namespace ScriptFoundry;

internal sealed record ScriptPackageContents(byte[] SchemaImage, byte[] BatchImage, IReadOnlyList<PackagedScriptEntry> Scripts);

internal sealed record PackagedScriptEntry(string Name, string ClassName, PackagedType DelegateType);
