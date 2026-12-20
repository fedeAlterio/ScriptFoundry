namespace ScriptFoundry.Tests;

public class PublicMemberBase
{
    public int InheritedValue { get; set; }

    public static int InheritedStaticValue => 13;

    public int CalculateInherited(int value)
    {
        return value + 3;
    }
}

public sealed class PublicMemberService : PublicMemberBase, IPublicMemberService
{
    public int Value { get; set; }

    public int ReadOnly => Value;

    public int PrivateSetter { get; private set; } = 7;

    public int InitOnly { get; init; }

    public PublicMemberChild Child { get; } = new();

    public int Field;

    public int this[int index] => index;

    public int Calculate(int value)
    {
        return value * 2;
    }

    public int Calculate(string value)
    {
        return value.Length;
    }

    public T Echo<T>(T value)
    {
        return value;
    }

    public int Optional(int value = 1)
    {
        return value;
    }

    public int Many(params int[] values)
    {
        return values.Length;
    }
}

public sealed class PublicMemberChild
{
    public int Value => 23;
}
