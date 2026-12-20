namespace ScriptFoundry;

[AttributeUsage(AttributeTargets.Parameter)]
public sealed class ScriptCallbackRestrictionAttribute : Attribute
{
    public bool CapturesOnlyScriptParametersAndContext { get; set; }

    public bool ForbidsAwaitAndWrites { get; set; }
}
