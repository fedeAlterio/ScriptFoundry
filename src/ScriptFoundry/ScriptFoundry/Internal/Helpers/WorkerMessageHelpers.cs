using System.Text.Json;
using System.Text;

namespace ScriptFoundry;

internal static class WorkerMessageHelpers
{
    public static WorkerMessage CreateWorkerPayload<TInput, TResult>(this ScriptSource source, TInput input, bool isAsync)
    {
        var request = new IsolatedScriptRequest(source.Value, IsolatedScriptProtocol.TypeCode(typeof(TInput)), IsolatedScriptProtocol.TypeCode(typeof(TResult)), JsonSerializer.SerializeToElement(input), isAsync);
        var payload = JsonSerializer.Serialize(request);

        if (payload.Length > IsolationConfiguration.MaxMessageLength)
        {
            throw ScriptFoundryException.WorkerInputTooLarge();
        }

        return new WorkerMessage(payload);
    }

    public static IsolatedScriptResponse ReadWorkerResponse(this WorkerMessage payload)
    {
        return JsonSerializer.Deserialize<IsolatedScriptResponse>(payload.Value) ?? throw ScriptFoundryException.EmptyWorkerResponse();
    }

    public static TResult ReadWorkerResult<TResult>(this IsolatedScriptResponse response)
    {
        var hasErrors = response.Diagnostics is { HasErrors: true };
        if (hasErrors)
        {
            throw ScriptFoundryException.CompilationFailed(response.Diagnostics!);
        }

        if (response.Error != null)
        {
            throw ScriptFoundryException.WorkerFailed(response.Error);
        }

        return response.Result.Deserialize<TResult>()!;
    }

    public static async Task<string> ReadBoundedMessageAsync(this TextReader reader, CancellationToken cancellationToken)
    {
        var result = new StringBuilder();
        var buffer = new char[IsolationConfiguration.ReadBufferSize];
        var read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken);

        while (read != 0)
        {
            var exceedsLimit = result.Length + read > IsolationConfiguration.MaxMessageLength;
            if (exceedsLimit)
            {
                throw ScriptFoundryException.WorkerMessageTooLarge();
            }

            result.Append(buffer, 0, read);
            read = await reader.ReadAsync(buffer.AsMemory(), cancellationToken);
        }

        return result.ToString();
    }
}
