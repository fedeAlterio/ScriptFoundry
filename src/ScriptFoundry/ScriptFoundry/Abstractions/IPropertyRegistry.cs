using System.Reflection;

namespace ScriptFoundry;

public interface IPropertyRegistry
{
    void Register(PropertyInfo property, bool allowRead = true, bool allowWrite = false);

    bool IsAllowed(PropertyInfo property, bool write);
}
