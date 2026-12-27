namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// A tool that reads each call's arguments before the MCP SDK binds them, and fails the call
/// with <see cref="ValidationFailed"/> (keyed by the arguments' published names) when one is
/// missing, leaves out a required property or can't be read as its parameter's type. Without it
/// the SDK throws while binding, and the client gets a generic error it can't act on.
/// </summary>
/// <param name="inner">The tool.</param>
/// <param name="arguments">Its arguments.</param>
internal sealed class ArgumentCheckingTool(McpServerTool inner, IReadOnlyList<ToolArgument> arguments)
    : DelegatingMcpServerTool(inner)
{
    /// <inheritdoc/>
    /// <exception cref="ToolErrorException">An argument is missing or can't be read.</exception>
    public override ValueTask<CallToolResult> InvokeAsync(
        RequestContext<CallToolRequestParams> request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        IDictionary<string, JsonElement>? given = request.Params?.Arguments;
        Dictionary<string, string[]> errors = new(StringComparer.Ordinal);
        foreach (ToolArgument argument in arguments)
        {
            if (given is null || !given.TryGetValue(argument.Name, out JsonElement value))
            {
                if (argument.IsRequired)
                {
                    errors[argument.Name] = [ToolArgument.MissingMessage];
                }
            }
            else
            {
                foreach ((string key, string message) in argument.Read(value))
                {
                    errors[key] = [message];
                }
            }
        }

        return errors.Count == 0
            ? base.InvokeAsync(request, cancellationToken)
            : throw new ToolErrorException(new ValidationFailed(errors));
    }
}
