using System;

namespace ScriptFoundry;

public sealed class ScriptContextSchemaConflictException : Exception
{
    private ScriptContextSchemaConflictException(string path) : base("The context schema has a duplicate or conflicting variable path: " + path)
    {
        Path = path;
    }

    public string Path { get; }

    public static ScriptContextSchemaConflictException ForPath(string path)
    {
        return new ScriptContextSchemaConflictException(path);
    }
}
