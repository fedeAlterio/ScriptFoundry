using System.Reflection;

namespace ScriptFoundry;

public interface IMethodRegistry
{
    void Register(MethodInfo method);

    bool IsAllowed(MethodInfo method);
}
