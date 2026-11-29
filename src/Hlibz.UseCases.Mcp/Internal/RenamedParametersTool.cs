namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// A tool whose parameters its input schema names by a naming policy: each call's arguments are
/// named back to the C# names before the inner tool binds them.
/// </summary>
/// <param name="inner">The tool.</param>
/// <param name="parameterNames">The C# name of each renamed parameter, by its published name.</param>
internal sealed class RenamedParametersTool(McpServerTool inner, IReadOnlyDictionary<string, string> parameterNames)
    : DelegatingMcpServerTool(inner)
{
    /// <inheritdoc/>
    public override ValueTask<CallToolResult> InvokeAsync(
        RequestContext<CallToolRequestParams> request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Params?.Arguments is { Count: > 0 } arguments)
        {
            request.Params.Arguments = arguments.ToDictionary(
                argument => parameterNames.GetValueOrDefault(argument.Key, argument.Key),
                argument => argument.Value,
                StringComparer.Ordinal);
        }

        return base.InvokeAsync(request, cancellationToken);
    }
}
