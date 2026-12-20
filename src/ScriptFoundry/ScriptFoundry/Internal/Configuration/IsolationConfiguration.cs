using System.Collections.ObjectModel;

namespace ScriptFoundry;

internal static class IsolationConfiguration
{
    internal const string DefaultDotnetHostPath = "dotnet";
    internal const int MaxMessageLength = 262_144;
    internal const int ReadBufferSize = 4_096;
    internal const double MaximumTimeoutMilliseconds = uint.MaxValue - 1;

    internal static ReadOnlyDictionary<string, Type> ScalarTypes { get; } = new(new Dictionary<string, Type>
    {
        ["bool"] = typeof(bool),
        ["byte"] = typeof(byte),
        ["sbyte"] = typeof(sbyte),
        ["short"] = typeof(short),
        ["ushort"] = typeof(ushort),
        ["int"] = typeof(int),
        ["uint"] = typeof(uint),
        ["long"] = typeof(long),
        ["ulong"] = typeof(ulong),
        ["float"] = typeof(float),
        ["double"] = typeof(double),
        ["decimal"] = typeof(decimal),
        ["char"] = typeof(char),
        ["string"] = typeof(string)
    });
}
