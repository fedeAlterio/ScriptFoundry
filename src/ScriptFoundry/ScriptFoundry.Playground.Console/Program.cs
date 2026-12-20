using ScriptFoundry;
using ScriptFoundry.Playground.Configuration;

var config = new SafeCompilerConfigurationBuilder()
    .AllowType<Task>(TypeAccess.PublicMembers)
    .AllowType<Vector3D>(TypeAccess.PublicMembers)
    .AllowType<VectorDescription>(TypeAccess.PublicMembers)
    .Build();

var compiler = new SafeCompiler(config);
using var compilationOutput = compiler.CompileBatch([
    ScriptDefinition.Create<Func<int, Task<int>>>("MyFunc",
    """
        var x = 2;
        await Task.Delay(1000);
        return a + 1 + x;
    """, ["a"]),
    ScriptDefinition.Create<Func<Vector3D>>("CreateVector", """
        return new Vector3D(3, 4, 0);
        """),
    ScriptDefinition.Create<Func<Vector3D>>("AddVectors", "return new Vector3D(1, 2, 3) + new Vector3D(4, 5, 6);"),
    ScriptDefinition.Create<Func<double>>("VectorLength", """
        var vector = new Vector3D(3, 4, 0);
        return vector.Length;
        """),
    ScriptDefinition.Create<Func<VectorDescription>>("DescribeVector", """
        var vector = new Vector3D(3, 4, 0);
        return new VectorDescription("example", vector);
        """)
    ]);

var myFunc = compilationOutput.GetFunction<Func<int, Task<int>>>("MyFunc");
var a = await myFunc(2);

Console.WriteLine(a);
var vector = compilationOutput.GetFunction<Func<Vector3D>>("CreateVector")();
var sum = compilationOutput.GetFunction<Func<Vector3D>>("AddVectors")();
Console.WriteLine($"Vector sum: ({sum.X}, {sum.Y}, {sum.Z})");
var length = compilationOutput.GetFunction<Func<double>>("VectorLength")();
var description = compilationOutput.GetFunction<Func<VectorDescription>>("DescribeVector")();

Console.WriteLine($"Vector3D: ({vector.X}, {vector.Y}, {vector.Z}), Length = {length}");
Console.WriteLine($"Class: {description.Name}, Length = {description.Vector.Length}");
Console.WriteLine($"Vector3D assembly: {typeof(Vector3D).Assembly.GetName().Name}");

var shouldPause = !args.Contains(PlaygroundConfiguration.SkipPauseArgument);
if (shouldPause)
{
    Console.ReadLine();
}

public readonly struct Vector3D
{
    public Vector3D(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public static Vector3D operator +(Vector3D left, Vector3D right)
    {
        return new Vector3D(left.X + right.X, left.Y + right.Y, left.Z + right.Z);
    }

    public static Vector3D operator -(Vector3D value)
    {
        return new Vector3D(-value.X, -value.Y, -value.Z);
    }

    public static Vector3D operator ++(Vector3D value)
    {
        return value + new Vector3D(1, 1, 1);
    }

    public static bool operator >(Vector3D left, Vector3D right)
    {
        return left.Length > right.Length;
    }

    public static bool operator <(Vector3D left, Vector3D right)
    {
        return left.Length < right.Length;
    }

    public double X { get; }

    public double Y { get; }

    public double Z { get; }

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
}

public sealed class VectorDescription
{
    public VectorDescription(string name, Vector3D vector)
    {
        Name = name;
        Vector = vector;
    }

    public string Name { get; }

    public Vector3D Vector { get; }
}

