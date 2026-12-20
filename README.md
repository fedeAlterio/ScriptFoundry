# ScriptFoundry

[![NuGet](https://img.shields.io/nuget/v/ScriptFoundry.svg)](https://www.nuget.org/packages/ScriptFoundry)

Compile a restricted subset of C# into typed `System.Func` delegates using Roslyn. Scripts execute compiled IL, with explicit authorization of types and members. Requires .NET 10.

## Installation

```
dotnet add package ScriptFoundry
```

[ScriptFoundry](https://www.nuget.org/packages/ScriptFoundry) is the compiler. [ScriptFoundry.ContextSource](https://www.nuget.org/packages/ScriptFoundry.ContextSource) is an optional netstandard2.0 package that generates context sources elsewhere (see below).

## Quick start

```csharp
using ScriptFoundry;

var compiler = new SafeCompiler();
using var script = compiler.Compile<Func<int, int>>("return x * 2;", "x");
Console.WriteLine(script.Function(21)); // 42
```

Parameter names follow the source; omitted names default to `arg0`, `arg1`, etc. Roslyn checks types, scopes, definite assignment, and return paths.

## Configuration and permissions

```csharp
var configuration = new SafeCompilerConfigurationBuilder()
    .AllowType<Vector3D>(TypeAccess.PublicMembers)
    .WithOptions(options => options with
    {
        CacheCapacity = 128,
        MaxBatchScripts = 2_000
    })
    .Build();

var compiler = new SafeCompiler(configuration);
```

| API | Purpose |
| --- | --- |
| `AllowType<T>()` / `AllowType(Type)` | Authorize a type without exposing its members (`TypeOnly`). |
| `AllowType<T>(TypeAccess.PublicMembers)` | Expose supported public methods, constructors, operators, and property accessors, including compatible inherited members. |
| `AllowMethod(MethodInfo)` | Authorize one exact method or operator overload. |
| `AllowExtensionMethods(Type, params string[])` | Authorize the extension methods of a static class, all of them or only the named ones, and let scripts call them with the dot syntax. |
| `AllowProperty(PropertyInfo, allowRead, allowWrite)` | Authorize reading and writing independently; compound assignments and increments require both. |
| `WithTypeRegistry` / `WithMethodRegistry` / `WithPropertyRegistry` | Supply custom authorization registries. |
| `WithOptions` | Set compiler options directly or update them with a function. |
| `AddDependency` / `AddDependencies` | Add assembly references without authorizing their types or members. |

Declaring, parameter, return, and property types must also be allowed. Permissions are additive: `TypeOnly` does not revoke previously granted access. Each `Build()` creates fresh default registries and snapshots dependencies; custom registries are reused by reference. Direct configuration through `SafeCompilerConfiguration` is also supported.

## Application types and operators

Public classes and structs from your application work alongside runtime types. Assemblies containing registered types are referenced automatically, preserving host type identity.

```csharp
// Vector3D is defined in the host application and authorized above.
using var script = compiler.Compile<Func<Vector3D>>("""
    return new Vector3D(1, 2, 3) + new Vector3D(4, 5, 6);
    """);
```

Supported custom operators include arithmetic, comparisons, bitwise operations, shifts, unary operations, and increments/decrements. Compound assignments are supported when they require no user-defined conversions. Custom conversions and short-circuit logical operators (`&&` / `||`) are excluded.

Constructors require `PublicMembers`. Optional parameters and named arguments written in parameter order are supported, as are object initializers that assign authorized properties of the created object (settable, `init`, and `required`). `params` and by-reference parameters, nested member initializers, and collection initializers are unsupported. Implicit parameterless struct construction is unsupported; explicit public struct constructors and public class constructors are supported. The playground defines `Vector3D` and `VectorDescription` in `Program.cs` and demonstrates both.

## Async scripts

`Func<..., Task>`, `Func<..., Task<T>>`, `Func<..., ValueTask>`, and `Func<..., ValueTask<T>>` signatures generate async methods and support `await` on authorized task-returning calls.

```csharp
var configuration = new SafeCompilerConfigurationBuilder()
    .AllowType<Task>(TypeAccess.PublicMembers)
    .Build();

using var script = new SafeCompiler(configuration)
    .Compile<Func<int, Task<int>>>("await Task.Delay(10); return x * 2;", "x");

int result = await script.Function(21); // 42
```

## Batch compilation

Compile different signatures into one assembly and one collectible load context:

```csharp
var definitions = new[]
{
    ScriptDefinition.Create<Func<int, int>>("double", "return x * 2;", "x"),
    ScriptDefinition.Create<Func<int, int, int>>("sum", "return x + y;", "x", "y")
};

using var batch = compiler.CompileBatch(definitions);
var sum = batch.GetFunction<Func<int, int, int>>("sum");
Console.WriteLine(sum(3, 5)); // 8
```

Batch compilation supports async signatures, cancellation, per-script diagnostics, and all-or-nothing validation. Scripts cannot call each other. `GetFunction<TDelegate>` requires the exact declared delegate type; `Functions` returns a read-only delegate snapshot and `Analyses` exposes each script's AST and diagnostics.

## Script contexts

Often you don't want a script to see your real objects (a database, a service, your application state). You want it to see a few **named values**, such as `stock` or `cart.discount`, and decide yourself where each one comes from. A script context does exactly that.

You describe the values in a schema. ScriptFoundry generates a small C# type, the context, with one typed property per value, and compiles it. The script reads and writes those properties as if they were ordinary fields. Behind each property, the generated code calls a method of a base class you write, and that is where you fetch or store the real value.

```text
script:              cart.discount = stock / 2;
generated context:   WriteVariable("cart.discount", ReadVariable<double>("stock") / 2)
your base class:     you decide what "stock" and "cart.discount" mean
```

No reflection is involved at run time: the context is real compiled code, and each access is a direct method call.

### 1. Write the base class

The generated context derives from this class. It needs:

- a constructor that takes an instance of the class itself; the generated context calls it with the object you pass in, and once with `null`;
- the accessor methods the schema uses (you only need the ones you use).

| Method | Called when |
| --- | --- |
| `T ReadVariable<T>(string path)` | the script reads a variable |
| `void WriteVariable<T>(string path, T value)` | the script writes a variable declared with `CanWrite: true` |
| `T CallFunction<T>(string name, object[] arguments)` | the script calls a schema function |
| `T ReadHostNode<T>(string path)` | the script uses a host node (see below) |

```csharp
public class ShopContext
{
    private readonly Shop _shop;

    public ShopContext(Shop shop)
    {
        _shop = shop;
    }

    // Used by the generated context, which derives from this class.
    protected ShopContext(ShopContext source)
    {
        _shop = source?._shop!;
    }

    public T ReadVariable<T>(string path)
    {
        object value = path switch
        {
            "stock" => _shop.Stock,
            "cart.discount" => _shop.Discount,
            _ when path.StartsWith("orders.") => _shop.OrderStatus[path.Split('.')[1]],
            _ => throw new KeyNotFoundException(path)
        };

        return (T)value;
    }

    public void WriteVariable<T>(string path, T value)
    {
        if (path == "cart.discount")
        {
            _shop.Discount = (double)(object)value!;
        }
    }

    public T CallFunction<T>(string name, object[] arguments)
    {
        object result = name switch
        {
            "clamp" => Math.Clamp((double)arguments[0], (double)arguments[1], (double)arguments[2]),
            _ => throw new KeyNotFoundException(name)
        };

        return (T)result;
    }
}
```

The accessor names can be changed with `ReadMethodName`, `WriteMethodName`, `CallFunctionMethodName`, and `ReadHostNodeMethodName`.

### 2. Describe the schema

```csharp
using var schema = ScriptContextSchema.Create(new ScriptContextSchemaConfiguration
{
    ContextBaseType = typeof(ShopContext),
    RootMembersAreContextMembers = true,
    Variables =
    [
        new ScriptVariableDefinition("stock", typeof(double)),
        new ScriptVariableDefinition("cart.discount", typeof(double), CanWrite: true),
        new ScriptVariableDefinition("orders.*.status", typeof(string))
    ],
    Functions =
    [
        new ScriptContextFunctionDefinition("clamp",
        [
            new ScriptParameter("value", typeof(double)),
            new ScriptParameter("min", typeof(double)),
            new ScriptParameter("max", typeof(double))
        ], typeof(double))
    ]
});
```

How the paths become things the script can write:

- `stock` becomes the property `stock`.
- `cart.discount` becomes the property `cart.discount`; dots create nested groups.
- `orders.*.status` becomes `orders["A42"].status`; the `*` becomes an indexer, and the id ends up in the path your base class receives (`"orders.A42.status"`).
- A function becomes a call through `Functions`, for example `Functions.clamp(stock, 0, 80)`.

Variables are read-only unless declared with `CanWrite: true`. Without `RootMembersAreContextMembers`, scripts reach the variables through `Variables`, as in `Variables.stock`. `NamesKeptOffTheContext` keeps some root names under `Variables` only.

**Slots.** If a variable has a `Slot` (`new ScriptVariableDefinition("stock", typeof(double)) { Slot = 0 }`), the context calls `ReadVariable<T>(int slot)` and `WriteVariable<T>(int slot, T value)` with that number instead of the path. That is faster when your values live in an array.

**Host nodes.** `new ScriptHostNodeDefinition("orders", typeof(OrderCollection))` puts one of your own objects at a path. The context gets it from `ReadHostNode<OrderCollection>("orders")` and forwards its public properties and methods, so the script can write `orders.Count` or `orders.Has("A42")`.

### 3. Compile scripts against the context

The context type is generated at run time, so you build the delegate type with `MakeGenericType`. Its first parameter is the context. `WithFirstParameterMembersInScope()` lets the script write `stock` instead of `context.stock`.

```csharp
var builder = new SafeCompilerConfigurationBuilder()
    .AllowType<ShopContext>();                       // TypeOnly: see the note below
foreach (var type in schema.Types)
{
    builder = builder.AllowType(type, TypeAccess.PublicMembers);
}

var signature = typeof(Func<,>).MakeGenericType(schema.ContextType, typeof(double));
using var batch = new SafeCompiler(builder.Build()).CompileBatch(
[
    ScriptDefinition.Create("updateDiscount", """
        var limited = Functions.clamp(stock, 0, 80);
        if (orders["A42"].status == "open")
        {
            cart.discount = limited / 2;
        }

        return limited;
        """, signature, "context").WithFirstParameterMembersInScope()
]);
```

> **Authorize the base class with `TypeOnly`.** With `TypeAccess.PublicMembers`, scripts could call `ReadVariable<T>(path)` directly with any path, bypassing the schema.

To run a script, ask the schema for a delegate that takes your own base class. It wraps your object in the generated context for you:

```csharp
var updateDiscount = schema.CreateHostInvoker<Func<ShopContext, double>>(batch.Functions["updateDiscount"]);
double result = updateDiscount(new ShopContext(shop));
```

`schema.VariableAccessedBy(property)` and `schema.FunctionNameCalledBy(method)` map the nodes of a script's AST (`batch.Analyses[name].Ast`) back to schema paths and function names. That tells you which variables a script reads and writes, for example to recompute it when they change.

## Script packages

A package saves compiled scripts and their context as bytes, so another process, or the same one after a restart, can load them without compiling again:

```csharp
byte[] package = ScriptPackage.Export([schema], batch);
File.WriteAllBytes("shop.scripts", package);

// later, possibly elsewhere
using var loaded = ScriptPackage.Load(File.ReadAllBytes("shop.scripts"), [typeof(ShopContext).Assembly]);
var updateDiscount = loaded.CreateHostInvoker<Func<ShopContext, double>>("updateDiscount");
double result = updateDiscount(new ShopContext(shop));
```

A package holds the compiled context, the compiled batch, and the name and delegate type of each script. `Load` takes the assemblies that contain your types, loads everything into a collectible load context (`Dispose` unloads it), and checks that every type and member of yours that the scripts use still exists. If you renamed `ReadVariable` since the export, for instance, `Load` fails immediately with `InvalidDataException`.

Schemas exported together must come from the same `ScriptContextSchema.Create` or `CreateMany` call.

> **Load only packages you produced.** `Load` does not repeat the authorization checks and the format carries no signature, so a modified package can run any code. Keep packages where only you can write them, or sign them yourself.

## Generating the context source elsewhere

The `ScriptFoundry.ContextSource` package (netstandard2.0) contains only the code that writes the context's C# source. `ScriptContextSourceWriter.WriteContextSource(description, namespaceName)` takes a `ScriptContextDescription`, which names types as strings instead of `Type` objects, and returns the same source that `ScriptContextSchema.Create` compiles. You can use it where the host types are not loaded, such as a source generator or an analyzer.

## Analysis and diagnostics

`Analyze<TDelegate>(source, parameterNames)` exposes a typed AST without emitting IL. `Compile<TDelegate>(ast, parameterNames)` accepts analyzed or manually constructed ASTs. Validation checks the original operations, generates C# from allowed nodes, and checks the generated operations again before compilation.

`ScriptCompilationException` carries structured diagnostics with IDs, messages, severity, and source positions. Compiled results expose `GeneratedSource` and `ScriptId` (or `BatchId`).

## Supported language

Supports local variables, blocks, assignments, arithmetic and logical expressions, comparisons, bitwise operations, shifts, increments/decrements, `if`/`else`, ternaries, `??`, `default`, standard casts, authorized member calls, indexers and construction, `return`, and `await`.

Supports `while`, `do`/`while`, and `for` loops with `break` and `continue`. A `for` loop may declare at most one variable and takes no expression initializers.

Supports `switch` statements (without `goto case`), switch expressions, and `is`, with constant, relational, type, declaration, `var`, discard, `not`/`and`/`or`, and property patterns (including `A.B:` member paths). Matched types must be allowed and property patterns read only properties the script may read. Positional, list, and slice patterns, and designations on property patterns, are rejected.

Supports local functions, including recursive and mutually recursive ones, with block or expression bodies and the `static` modifier. They may be `async` when they return `Task`, `Task<T>`, `ValueTask`, or `ValueTask<T>`. Generic local functions, attributes, and `ref`, `params`, or optional parameters are rejected, and a local function cannot be converted to a delegate.

Loop iterations, local function calls, and lambda calls share one step budget per run (`MaxLoopIterationsAndLocalFunctionCalls`), and local function calls are limited in depth (`MaxLocalFunctionCallDepth`). Exceeding either throws `ScriptExecutionLimitExceededException`. Scripts without loops, local functions, or lambdas carry no counting code.

Lambdas, including `async` lambdas, are supported only as arguments to authorized methods (callbacks); storing a lambda in a local and invoking it is rejected. A host method can mark a delegate parameter with `[ScriptCallbackRestriction]`: `CapturesOnlyScriptParametersAndContext` rejects callbacks that use locals declared outside them, and `ForbidsAwaitAndWrites` rejects callbacks that await or assign outside their own locals.

Extension methods are supported for static classes authorized with `AllowExtensionMethods` or with `AllowType(type, TypeAccess.PublicMembers)`. The script writes `price.WithVat(0.22)`; the compiler checks and emits the call exactly as the static call `PriceExtensions.WithVat(price, 0.22)`, so an extension method needs the same authorization as any static method. Only the authorized classes are imported (`using static`), so extension methods of other classes are not in scope. When two authorized classes declare the same extension method, the call is ambiguous and is rejected (`CS0121`).

```csharp
var configuration = new SafeCompilerConfigurationBuilder()
    .AllowExtensionMethods(typeof(Enumerable), nameof(Enumerable.Where), nameof(Enumerable.Select), nameof(Enumerable.Sum))
    .AllowType<IEnumerable<double>>()
    .AllowType<IReadOnlyList<double>>()
    .AllowType<Func<double, bool>>()
    .AllowType<Func<double, double>>()
    .Build();

using var script = new SafeCompiler(configuration).Compile<Func<IReadOnlyList<double>, double>>("""
    return prices
        .Where(price => price > 10)
        .Select(price => price * 2)
        .Sum();
    """, "prices");
```

Loops inside host methods, such as the iteration of a LINQ operator, run outside the script and do not count steps by themselves. Every call to a script lambda counts one step, so an operator that calls a script callback per element stops at the step limit. Operators that iterate without a callback (`Count()`, `Sum()`) do not count steps: do not authorize generators such as `Enumerable.Range` or `Enumerable.Repeat`, so sequences only come from the host, and use process isolation with a timeout for untrusted scripts.

Collection expressions (`[a, b, c]`, without spreads) are supported when their target type is `IEnumerable<T>`, `IReadOnlyCollection<T>`, or `IReadOnlyList<T>` and that type is allowed.

String interpolation is supported without alignment or format clauses and is compiled as concatenation. Interpolated values and concatenation operands must be strings, numbers, booleans, or chars, so no implicit `ToString` call is made on other types.

Authorized closed generic methods are supported. Named arguments must follow parameter order.

Rejects `foreach`, `goto`, `lock`, cross-script calls, arrays, delegate invocation, fields other than constants, reflection, `GetType`, `typeof`, `dynamic`, `unsafe`, directives, and unsupported syntax. `params` and by-reference arguments are excluded.

Primitive scalar types, `void`, `Task`, and `CancellationToken` are preauthorized; their members still require permission. `Task<T>` and `Nullable<T>` require allowed arguments; other closed generic types require explicit registration too.

## Cache, lifetime, and limits

A bounded cache stores IL images, not delegates; authorization is rechecked on cache hits. `ClearCache()` clears it and `CachedCompilationCount` reports its size. Each compilation loads a new collectible assembly; batch functions share one. Dispose results when finished. Retained delegates, snapshots, or running calls delay unloading.

| `SafeCompilerOptions` | Default |
| --- | ---: |
| `MaxSourceLength` | 32,768 characters per script |
| `MaxAstNodes` | 4,096 |
| `MaxAstDepth` | 64 |
| `CacheCapacity` | 64 images |
| `MaxBatchScripts` | 10,000 |
| `MaxBatchSourceLength` | 8,388,608 total characters |
| `MaxLoopIterationsAndLocalFunctionCalls` | 100,000 steps per run |
| `MaxLocalFunctionCallDepth` | 64 |

The last two are runtime step limits; the others are compilation limits. None of them are runtime memory or CPU quotas. Dependencies must provide assembly metadata on disk; single-file publishing, trimming, and NativeAOT are unsupported.

## Cancellation and process isolation

Compilation accepts cancellation tokens. `ScriptExecution.RunAsync(operation, timeout, cancellationToken)` supports cooperative execution cancellation; it cannot forcibly interrupt synchronous code or members that ignore cancellation.

`IsolatedScriptRunner` executes scripts in `ScriptFoundry.Worker`, with one scalar input (`arg0`) and scalar result, including strings and decimals. `IsolatedScriptOptions` configures the .NET host, source limit, and timeout. The timeout covers startup, compilation, and execution; expiry terminates the worker process tree. Deploy the worker's full output directory, including dependencies and runtime files.

Authorization is not a security sandbox. Allowed members retain their effects, and virtual/interface calls use host-provided implementations. The worker runs with host credentials and does not impose OS memory, CPU, filesystem, or network restrictions.

## Build and examples

```shell
dotnet build src/ScriptFoundry/ScriptFoundry.slnx -c Release
dotnet test --solution src/ScriptFoundry/ScriptFoundry.slnx -c Release
dotnet run --project src/ScriptFoundry/ScriptFoundry.Playground.Console -c Release -- --no-pause
dotnet run --project src/ScriptFoundry/ScriptFoundry.Playground.Console -c Release -- --benchmark
```
