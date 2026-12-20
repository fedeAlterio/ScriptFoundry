namespace ScriptFoundry;

public interface IScriptContextVariables<out TVariables>
{
    TVariables Variables { get; }
}
