namespace ScriptFoundry;

public partial class ScriptFoundryException
{
    internal static ScriptCompilationException CallbackCapturesOuterLocal(string name)
    {
        return ScriptCompilationException.Security($"This callback may use only its own locals, the script parameters and the context: \"{name}\" is declared outside it.");
    }

    internal static ScriptCompilationException CallbackCapturesReassignedParameter(string name)
    {
        return ScriptCompilationException.Security($"This callback may use only script parameters that are never reassigned: \"{name}\" is assigned in the script.");
    }

    internal static ScriptCompilationException CallbackAwaitsOrWrites()
    {
        return ScriptCompilationException.Security("This callback may only read: it cannot await or assign anything but its own locals.");
    }
}
