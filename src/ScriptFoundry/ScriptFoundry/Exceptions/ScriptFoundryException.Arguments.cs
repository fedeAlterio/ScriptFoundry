namespace ScriptFoundry;

public partial class ScriptFoundryException
{
    internal static ScriptCompilationException NamedArgumentsOutOfParameterOrder()
    {
        return ScriptCompilationException.Security("Named arguments must follow the order of the parameters, so that arguments are evaluated in the order they are written.");
    }
}
