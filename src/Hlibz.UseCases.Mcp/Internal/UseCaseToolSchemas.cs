using Hlibz.XmlDocs;

namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// The schema options of the tools: the app's own transform, then strongly-typed IDs as the
/// value they wrap, then the XML summaries (which describe only a schema without a description,
/// so an ID keeps its property's), then the described rules, whose sentences follow the summary.
/// </summary>
internal static class UseCaseToolSchemas
{
    private static readonly string[] KeptFromId = ["description", "default"];

    /// <summary>Creates the schema options.</summary>
    /// <param name="options">The tool options.</param>
    /// <param name="serializerOptions">The JSON options the IDs' values are described with.</param>
    /// <returns>The schema options.</returns>
    public static AIJsonSchemaCreateOptions Create(UseCaseToolOptions options, JsonSerializerOptions serializerOptions)
    {
        Func<AIJsonSchemaCreateContext, JsonNode, JsonNode>? appTransform =
            options.SchemaCreateOptions.TransformSchemaNode;
        Func<Type, Type?> idValueTypeOf = options.IdValueTypeOf ?? DefaultIdValueTypeOf;
        AIJsonSchemaCreateOptions withIds = options.SchemaCreateOptions with
        {
            TransformSchemaNode = (context, node) => AsIdValue(
                context,
                appTransform is null ? node : appTransform(context, node),
                idValueTypeOf,
                serializerOptions),
        };
        AIJsonSchemaCreateOptions described = withIds.WithXmlDocumentation(options.XmlDocumentation);

        // ! WithXmlDocumentation always sets a transform.
        Func<AIJsonSchemaCreateContext, JsonNode, JsonNode> summaries = described.TransformSchemaNode!;
        return described with
        {
            TransformSchemaNode = (context, node) => DescribeRules(context, summaries(context, node)),
        };
    }

    /// <summary>
    /// The default IDs: a struct whose only public instance property is <c>Value</c>.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The type of its <c>Value</c>, or <see langword="null"/>.</returns>
    internal static Type? DefaultIdValueTypeOf(Type type)
    {
        if (!type.IsValueType || type.IsPrimitive || type.IsEnum || Nullable.GetUnderlyingType(type) is not null)
        {
            return null;
        }

        PropertyInfo[] properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        return properties is [{ Name: "Value" } value] ? value.PropertyType : null;
    }

    private static JsonNode AsIdValue(
        AIJsonSchemaCreateContext context,
        JsonNode node,
        Func<Type, Type?> idValueTypeOf,
        JsonSerializerOptions serializerOptions)
    {
        Type type = context.TypeInfo.Type;
        Type? underlying = Nullable.GetUnderlyingType(type);
        if (idValueTypeOf(underlying ?? type) is not { } valueType)
        {
            return node;
        }

        JsonObject schema = JsonNode.Parse(
                AIJsonUtilities.CreateJsonSchema(valueType, serializerOptions: serializerOptions).GetRawText())
            as JsonObject ?? [];
        schema.Remove("$schema");
        if (underlying is not null && schema["type"] is JsonValue single && single.TryGetValue(out string? name))
        {
            schema["type"] = new JsonArray(name, "null");
        }

        if (node is JsonObject original)
        {
            foreach (string kept in KeptFromId)
            {
                if (original[kept] is { } value)
                {
                    schema[kept] = value.DeepClone();
                }
            }
        }

        return schema;
    }

    private static JsonNode DescribeRules(AIJsonSchemaCreateContext context, JsonNode node)
    {
        if (node is JsonObject schema)
        {
            Type type = context.TypeInfo.Type;
            DescribedRuleWriter.Write(
                schema,
                [
                    Nullable.GetUnderlyingType(type) ?? type,
                    context.PropertyInfo?.AttributeProvider,
                    context.PropertyInfo?.AssociatedParameter?.AttributeProvider,
                ]);
        }

        return node;
    }
}
