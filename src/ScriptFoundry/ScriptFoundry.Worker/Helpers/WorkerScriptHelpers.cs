using System.Text.Json;
using ScriptFoundry.Worker.Configuration;

namespace ScriptFoundry.Worker.Helpers;

public static class WorkerScriptHelpers
{
    public static async Task<IsolatedScriptResponse> ExecuteScriptAsync<TInput, TResult>(IsolatedScriptRequest request)
    {
        var compiler = new SafeCompiler(WorkerConfiguration.CompilerConfiguration);
        var input = request.Input.Deserialize<TInput>()!;
        var result = request.IsAsync ? await compiler.ExecuteAsynchronousScript<TInput, TResult>(request.Source, input) : compiler.ExecuteSynchronousScript<TInput, TResult>(request.Source, input);

        return new IsolatedScriptResponse(JsonSerializer.SerializeToElement(result));
    }

    private static async Task<TResult> ExecuteAsynchronousScript<TInput, TResult>(this SafeCompiler compiler, string source, TInput input)
    {
        using var script = compiler.Compile<Func<TInput, Task<TResult>>>(source);

        return await script.Function(input);
    }

    private static TResult ExecuteSynchronousScript<TInput, TResult>(this SafeCompiler compiler, string source, TInput input)
    {
        using var script = compiler.Compile<Func<TInput, TResult>>(source);

        return script.Function(input);
    }
}
