using System.Reflection;
using System.Text.Json;

namespace ScriptFoundry.Worker.Helpers;

internal static class WorkerHostHelpers
{
    public static async Task RunWorkerAsync()
    {
        try
        {
            var request = await ReadRequestAsync();
            var response = await request.ExecuteRequestAsync();
            await response.WriteResponseAsync();
        }
        catch (Exception exception)
        {
            var response = exception.CreateErrorResponse();
            await response.WriteResponseAsync();
        }
    }

    public static async Task<IsolatedScriptResponse> ExecuteRequestAsync(this IsolatedScriptRequest request)
    {
        var inputType = IsolatedScriptProtocol.ResolveType(request.InputType);
        var resultType = IsolatedScriptProtocol.ResolveType(request.ResultType);
        var entryPoint = typeof(WorkerScriptHelpers).GetMethod(nameof(WorkerScriptHelpers.ExecuteScriptAsync))!.MakeGenericMethod(inputType, resultType);

        return await (Task<IsolatedScriptResponse>)entryPoint.Invoke(null, [request])!;
    }

    public static IsolatedScriptResponse CreateErrorResponse(this Exception exception)
    {
        if (exception is TargetInvocationException { InnerException: { } inner })
        {
            exception = inner;
        }

        return exception is ScriptCompilationException compilation ? new IsolatedScriptResponse(default, compilation.Diagnostics) : new IsolatedScriptResponse(default, Error: exception.Message);
    }

    public static Task WriteResponseAsync(this IsolatedScriptResponse response)
    {
        var payload = response.SerializeResponse();

        return Console.Out.WriteAsync(payload);
    }

    private static async Task<IsolatedScriptRequest> ReadRequestAsync()
    {
        var payload = await IsolatedScriptProtocol.ReadBoundedAsync(Console.In, CancellationToken.None);

        return JsonSerializer.Deserialize<IsolatedScriptRequest>(payload) ?? throw ScriptFoundryException.MissingWorkerRequest();
    }

    private static string SerializeResponse(this IsolatedScriptResponse response)
    {
        if (response.Result.ValueKind == JsonValueKind.Undefined)
        {
            response = response with
            {
                Result = JsonSerializer.SerializeToElement<object?>(null)
            };
        }

        var payload = JsonSerializer.Serialize(response);

        if (payload.Length > IsolatedScriptProtocol.MaxMessageLength)
        {
            var error = ScriptFoundryException.WorkerResultTooLarge();
            var errorResponse = error.CreateErrorResponse() with
            {
                Result = JsonSerializer.SerializeToElement<object?>(null)
            };

            return JsonSerializer.Serialize(errorResponse);
        }

        return payload;
    }
}
