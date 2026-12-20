namespace ScriptFoundry.Tests;

public interface IPublicMemberParent
{
    int Calculate(int value);
}

public interface IPublicMemberService : IPublicMemberParent
{
}
