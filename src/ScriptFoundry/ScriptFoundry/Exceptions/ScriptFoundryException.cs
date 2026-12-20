using System.Reflection;

namespace ScriptFoundry;

/// <summary>Centralizes exception creation while preserving the public exception contracts.</summary>
public partial class ScriptFoundryException : Exception
{
    public ScriptFoundryException(string message, Exception? innerException = null) : base(message, innerException)
    {
    }

    public static ScriptCompilationException CompilationFailed(CompilationDiagnostics diagnostics)
    {
        return new ScriptCompilationException(diagnostics);
    }

    public static ArgumentNullException MissingArgument(string? parameterName)
    {
        return new ArgumentNullException(parameterName);
    }

    public static ArgumentException InvalidMethodRegistration()
    {
        return new ArgumentException("Only public, closed, ordinary methods with value parameters can be registered.", "method");
    }

    public static ArgumentException InaccessibleType()
    {
        return new ArgumentException("Type is not accessible to scripts.", "type");
    }

    public static ArgumentException InvalidPropertyRegistration()
    {
        return new ArgumentException("Property accessors must be public and must not be indexers or init-only setters.", "property");
    }

    public static ArgumentException InvalidDelegate()
    {
        return new ArgumentException("A strongly typed System.Func delegate is required.");
    }

    public static ArgumentException InvalidHostInvoker(Type delegateType)
    {
        return new ArgumentException("The host delegate " + delegateType + " must take the context base type first and the remaining script parameters in order.", "script");
    }

    public static ArgumentException InvalidParameterCount()
    {
        return new ArgumentException("Provide one name per delegate parameter.", "names");
    }

    public static ArgumentException DuplicateParameterNames()
    {
        return new ArgumentException("Parameter names must be unique.", "names");
    }

    public static ArgumentOutOfRangeException InvalidOptions()
    {
        return new ArgumentOutOfRangeException("options");
    }

    public static ArgumentOutOfRangeException InvalidTimeout()
    {
        return new ArgumentOutOfRangeException("timeout");
    }

    public static InvalidOperationException CompilationDataDiscarded(string owner)
    {
        return new InvalidOperationException(owner + " compilation data was discarded after compilation.");
    }

    public static ObjectDisposedException DisposedScript(string name)
    {
        return new ObjectDisposedException(name);
    }

    public static PlatformNotSupportedException MissingPlatformMetadata()
    {
        return new PlatformNotSupportedException("A .NET runtime with assembly metadata is required.");
    }

    public static NotSupportedException UnsupportedDependencies()
    {
        return new NotSupportedException("Dependencies must expose on-disk assembly metadata.");
    }

    public static FileNotFoundException MissingWorker(string path)
    {
        return new FileNotFoundException("Build or publish ScriptFoundry.Worker first.", path);
    }

    public static InvalidOperationException WorkerDidNotStart()
    {
        return new InvalidOperationException("Unable to start the script worker.");
    }

    public static InvalidOperationException WorkerExited(int exitCode, string error)
    {
        return new InvalidOperationException($"Script worker exited with code {exitCode}: {error}");
    }

    public static InvalidOperationException EmptyWorkerResponse()
    {
        return new InvalidOperationException("Empty worker response.");
    }

    public static InvalidOperationException WorkerFailed(string message)
    {
        return new InvalidOperationException(message);
    }

    public static TimeoutException WorkerTimedOut(Exception? innerException = null)
    {
        return new TimeoutException("Script worker exceeded its deadline and was terminated.", innerException);
    }

    public static InvalidOperationException WorkerMessageTooLarge()
    {
        return new InvalidOperationException("Worker message size limit exceeded.");
    }

    public static ArgumentException WorkerInputTooLarge()
    {
        return new ArgumentException("Worker message size limit exceeded.", "input");
    }

    public static ArgumentException UnsupportedScalarType()
    {
        return new ArgumentException("The isolated worker supports only primitive scalar types, decimal and string.", "type");
    }

    public static ArgumentException UnsupportedTypeCode()
    {
        return new ArgumentException("Unsupported worker type code.", "code");
    }

    public static ArgumentException MissingWorkerRequest()
    {
        return new ArgumentException("Missing worker request.");
    }

    public static InvalidOperationException WorkerResultTooLarge()
    {
        return new InvalidOperationException("Worker result size limit exceeded.");
    }

    internal static ScriptCompilationException TypeNotRegistered(Type type, string role = "Type")
    {
        return ScriptCompilationException.Security($"{role} is not registered: {type}.");
    }

    internal static ScriptCompilationException MethodNotRegistered(MethodInfo method)
    {
        return ScriptCompilationException.Security($"Method is not registered: {method}.");
    }

    internal static ScriptCompilationException MethodNotAllowed(MethodInfo method)
    {
        return ScriptCompilationException.Security($"Method is not allowed: {method}.");
    }

    internal static ScriptCompilationException PropertyNotAllowed(PropertyInfo property)
    {
        return ScriptCompilationException.Security($"Property accessor is not allowed: {property}.");
    }

    internal static ScriptCompilationException PropertyNotRegistered(PropertyInfo property)
    {
        return ScriptCompilationException.Security($"Property accessor is not registered: {property}.");
    }

    internal static ScriptCompilationException UnsupportedType(object symbol)
    {
        return ScriptCompilationException.Security($"Unsupported type: {symbol}.");
    }

    internal static ScriptCompilationException UnresolvedType(object symbol)
    {
        return ScriptCompilationException.Security($"Cannot resolve type {symbol}.");
    }

    internal static ScriptCompilationException UnsupportedMethod(object symbol)
    {
        return ScriptCompilationException.Security($"Unsupported method: {symbol}.");
    }

    internal static ScriptCompilationException UnresolvedMethod(object? symbol = null)
    {
        var message = symbol == null ? "Unresolved method." : $"Cannot resolve method {symbol}.";

        return ScriptCompilationException.Security(message);
    }

    internal static ScriptCompilationException UnsupportedProperty(object symbol)
    {
        return ScriptCompilationException.Security($"Unsupported property {symbol}.");
    }

    internal static ScriptCompilationException InvalidIdentifier(string name)
    {
        return ScriptCompilationException.Security($"Invalid identifier: {name}.");
    }

    internal static ScriptCompilationException UnsupportedOperation(object kind)
    {
        return ScriptCompilationException.Security($"Operation is not permitted: {kind}.");
    }

    internal static ScriptCompilationException UnsupportedStatement(object kind)
    {
        return ScriptCompilationException.Security($"Statement is not permitted: {kind}.");
    }

    internal static ScriptCompilationException UnsupportedExpression(object kind)
    {
        return ScriptCompilationException.Security($"Expression is not permitted: {kind}.");
    }

    internal static ScriptCompilationException SourceTooLong()
    {
        return ScriptCompilationException.Security("Source length limit exceeded.");
    }

    internal static ScriptCompilationException GeneratedSourceTooLong()
    {
        return ScriptCompilationException.Security("Generated source length limit exceeded.");
    }

    internal static ScriptCompilationException AstTooComplex()
    {
        return ScriptCompilationException.Security("AST complexity limit exceeded.");
    }

    internal static ScriptCompilationException SyntaxTooComplex()
    {
        return ScriptCompilationException.Security("Syntax complexity limit exceeded.");
    }

    internal static ScriptCompilationException PreprocessorDirective()
    {
        return ScriptCompilationException.Security("Preprocessor directives are forbidden.");
    }

    internal static ScriptCompilationException InvalidScriptBody()
    {
        return ScriptCompilationException.Security("The script must contain only a method body.");
    }

    internal static ScriptCompilationException ImplicitStringConversion()
    {
        return ScriptCompilationException.Security("String concatenation and interpolation only accept strings, numbers, booleans and chars; call an allowed method to turn other values into text.");
    }

    internal static ScriptCompilationException InvalidContextSchema(string path)
    {
        return ScriptCompilationException.Security("The context schema has a duplicate or conflicting variable path: " + path);
    }

    internal static ScriptCompilationException InvalidCallback()
    {
        return ScriptCompilationException.Security("Callbacks must have an authorized Func signature and may only appear inline as method arguments.");
    }

    internal static ScriptCompilationException UnsupportedAwaitable()
    {
        return ScriptCompilationException.Security("Only Task, Task<T>, ValueTask and ValueTask<T> can be awaited.");
    }

    internal static ScriptCompilationException UnsupportedArguments()
    {
        return ScriptCompilationException.Security("Named and ref arguments are not supported.");
    }

    internal static ScriptCompilationException MissingReceiver()
    {
        return ScriptCompilationException.Security("An instance receiver is required.");
    }

    internal static ScriptCompilationException UnknownStatement()
    {
        return ScriptCompilationException.Security("Unknown AST statement.");
    }

    internal static ScriptCompilationException UnknownExpression()
    {
        return ScriptCompilationException.Security("Unknown AST expression.");
    }

    internal static ScriptCompilationException InvalidAssignmentTarget()
    {
        return ScriptCompilationException.Security("Assignments can target only variables and registered properties.");
    }

    internal static ScriptCompilationException UnsupportedOperator(string category)
    {
        return ScriptCompilationException.Security($"Unsupported {category} operator.");
    }

    internal static ScriptCompilationException ConstantTypeMismatch()
    {
        return ScriptCompilationException.Security("Constant type mismatch.");
    }

    internal static ScriptCompilationException UnsupportedLocalFunction(string name)
    {
        return ScriptCompilationException.Security($"Local function {name} is not supported: local functions cannot be async, generic or annotated, and their parameters cannot be ref, out, in, params or optional.");
    }

    internal static ScriptCompilationException UnsupportedForLoop()
    {
        return ScriptCompilationException.Security("A for loop can declare at most one variable and cannot initialize existing variables.");
    }

    internal static ScriptCompilationException ReservedIdentifier(string name)
    {
        return ScriptCompilationException.Security($"Identifier {name} is reserved for code generated by ScriptFoundry.");
    }

    internal static ScriptExecutionLimitExceededException StepLimitExceeded(long limit)
    {
        return new ScriptExecutionLimitExceededException($"The script exceeded its limit of {limit} loop iterations and local function calls.");
    }

    internal static ScriptExecutionLimitExceededException CallDepthLimitExceeded(int limit)
    {
        return new ScriptExecutionLimitExceededException($"The script exceeded its limit of {limit} nested local function calls.");
    }

    internal static ScriptCompilationException UnsupportedConstant()
    {
        return ScriptCompilationException.Security("Unsupported constant.");
    }
}
