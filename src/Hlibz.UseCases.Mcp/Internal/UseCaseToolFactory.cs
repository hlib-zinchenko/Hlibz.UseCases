using System.Text.Json.Serialization.Metadata;

namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// Creates one tool: the MCP SDK's, with the options' JSON and schemas, its own parameters'
/// rules added, its parameters named by the policy, and the app's last change to its input schema.
/// </summary>
/// <param name="options">The tool options.</param>
internal sealed class UseCaseToolFactory(UseCaseToolOptions options)
{
    private readonly JsonSerializerOptions _serializerOptions =
        options.SerializerOptions ?? ModelContextProtocol.McpJsonUtilities.DefaultOptions;

    private AIJsonSchemaCreateOptions? _schemaOptions;

    /// <summary>Creates the tool of a method.</summary>
    /// <param name="method">The tool method.</param>
    /// <param name="services">The services its parameters resolve from.</param>
    /// <returns>The tool.</returns>
    public McpServerTool Create(MethodInfo method, IServiceProvider services)
    {
        _schemaOptions ??= UseCaseToolSchemas.Create(options, _serializerOptions);
        McpServerTool tool = McpServerTool.Create(
            method,
            target: null,
            new McpServerToolCreateOptions
            {
                Services = services,
                SerializerOptions = _serializerOptions,
                SchemaCreateOptions = _schemaOptions,
            });

        if (JsonNode.Parse(tool.ProtocolTool.InputSchema.GetRawText()) is not JsonObject schema)
        {
            return tool;
        }

        DescribeParameters(schema, method);
        List<(string Name, Type Type)> bound = BoundParameters(schema, method);
        Dictionary<string, string> renamed = options.ParameterNamingPolicy is { } policy
            ? Rename(schema, policy)
            : [];
        options.TransformInputSchema?.Invoke(method, schema);
        tool.ProtocolTool.InputSchema = JsonSerializer.SerializeToElement(schema, ModelContextProtocol.McpJsonUtilities.DefaultOptions);
        McpServerTool named = renamed.Count == 0 ? tool : new RenamedParametersTool(tool, renamed);
        return bound.Count == 0
            ? named
            : new ArgumentCheckingTool(named, Arguments(schema, bound, options.ParameterNamingPolicy, _serializerOptions));
    }

    /// <summary>
    /// The parameters a call's arguments bind to: those the input schema lists (not services,
    /// the request or the cancellation token). One renamed with <c>[AIParameterName]</c> isn't
    /// found, and is left to the SDK.
    /// </summary>
    private static List<(string Name, Type Type)> BoundParameters(JsonObject schema, MethodInfo method)
    {
        if (schema["properties"] is not JsonObject properties)
        {
            return [];
        }

        return
        [
            .. method.GetParameters()
                .Where(parameter => parameter.Name is { } name && properties.ContainsKey(name))
                .Select(static parameter => (parameter.Name!, parameter.ParameterType)),
        ];
    }

    /// <summary>The arguments a call gives, by their published names, as the final schema describes them.</summary>
    private static List<ToolArgument> Arguments(
        JsonObject schema,
        List<(string Name, Type Type)> bound,
        JsonNamingPolicy? policy,
        JsonSerializerOptions serializerOptions)
    {
        HashSet<string> required = schema["required"] is JsonArray names
            ? [.. names.OfType<JsonValue>().Select(static name => name.GetValue<string>())]
            : [];
        JsonObject? properties = schema["properties"] as JsonObject;
        return
        [
            .. bound.Select(parameter =>
            {
                string published = policy?.ConvertName(parameter.Name) ?? parameter.Name;
                return new ToolArgument(
                    published,
                    required.Contains(published),
                    serializerOptions.TryGetTypeInfo(parameter.Type, out JsonTypeInfo? typeInfo) ? typeInfo : null,
                    properties?[published]?.DeepClone() as JsonObject);
            }),
        ];
    }

    /// <summary>
    /// Writes the rules on the method's own parameters, which the schema transform never sees.
    /// </summary>
    private static void DescribeParameters(JsonObject schema, MethodInfo method)
    {
        if (schema["properties"] is not JsonObject properties)
        {
            return;
        }

        foreach (ParameterInfo parameter in method.GetParameters())
        {
            if (parameter.Name is { } name && properties[name] is JsonObject property)
            {
                DescribedRuleWriter.Write(property, [parameter]);
            }
        }
    }

    /// <summary>Names the parameters by the policy.</summary>
    /// <returns>The C# name of each renamed parameter, by its new name.</returns>
    private static Dictionary<string, string> Rename(JsonObject schema, JsonNamingPolicy policy)
    {
        Dictionary<string, string> renamed = new(StringComparer.Ordinal);
        if (schema["properties"] is JsonObject properties)
        {
            JsonObject named = [];
            foreach ((string name, JsonNode? property) in properties.ToList())
            {
                string published = policy.ConvertName(name);
                if (published != name)
                {
                    renamed[published] = name;
                }

                properties.Remove(name);
                named[published] = property;
            }

            schema["properties"] = named;
        }

        if (schema["required"] is JsonArray required)
        {
            schema["required"] = new JsonArray(
            [
                .. required
                    .OfType<JsonValue>()
                    .Select(name => (JsonNode?)JsonValue.Create(policy.ConvertName(name.GetValue<string>()))),
            ]);
        }

        return renamed;
    }
}
