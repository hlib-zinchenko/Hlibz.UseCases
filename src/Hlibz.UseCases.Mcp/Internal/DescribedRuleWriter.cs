namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// Writes <see cref="IDescribedRule"/>s into JSON schemas as Hlibz.OpenApi.UseCases writes them
/// into OpenAPI documents: the JSON Schema keywords, and each sentence as its own paragraph of
/// <c>description</c>, after what is already there (the XML summary).
/// </summary>
internal static class DescribedRuleWriter
{
    private const string Description = "description";
    private const string ParagraphBreak = "\n\n";

    /// <summary>Writes the rules on an attribute provider into a schema.</summary>
    /// <param name="schema">The schema.</param>
    /// <param name="providers">The type, property or parameter the rules sit on.</param>
    public static void Write(JsonObject schema, IEnumerable<ICustomAttributeProvider?> providers)
    {
        IEnumerable<IDescribedRule> rules = providers
            .OfType<ICustomAttributeProvider>()
            .Distinct()
            .SelectMany(static provider => provider.GetCustomAttributes(inherit: true))
            .OfType<IDescribedRule>();
        foreach (IDescribedRule rule in rules)
        {
            RuleDescription description = new();
            rule.Describe(description);
            Write(schema, description);
        }
    }

    private static void Write(JsonObject schema, RuleDescription rule)
    {
        Set(schema, "pattern", rule.Pattern);
        Set(schema, "minLength", rule.MinLength);
        Set(schema, "maxLength", rule.MaxLength);
        Set(schema, "minimum", rule.Minimum);
        Set(schema, "maximum", rule.Maximum);
        Set(schema, "exclusiveMinimum", rule.ExclusiveMinimum);
        Set(schema, "exclusiveMaximum", rule.ExclusiveMaximum);
        Set(schema, "minItems", rule.MinItems);
        Set(schema, "maxItems", rule.MaxItems);
        Set(schema, "uniqueItems", rule.UniqueItems);
        if (rule.NotConst is { } value)
        {
            schema["not"] = new JsonObject { ["const"] = value.DeepClone() };
        }

        foreach ((string keyword, JsonNode? keywordValue) in rule.Keywords)
        {
            schema[keyword] = keywordValue?.DeepClone();
        }

        foreach (string text in rule.Texts)
        {
            AddText(schema, text);
        }
    }

    private static void AddText(JsonObject schema, string text)
    {
        string? description = schema[Description] is JsonValue value && value.TryGetValue(out string? existing)
            ? existing
            : null;
        if (string.IsNullOrEmpty(description))
        {
            schema.Remove(Description);
            schema.Insert(0, Description, text);
        }
        else if (!description.Split(ParagraphBreak).Contains(text, StringComparer.Ordinal))
        {
            schema[Description] = description + ParagraphBreak + text;
        }
    }

    private static void Set<T>(JsonObject schema, string keyword, T? value)
        where T : struct
    {
        if (value is { } set)
        {
            schema[keyword] = JsonValue.Create(set);
        }
    }

    private static void Set(JsonObject schema, string keyword, string? value)
    {
        if (value is not null)
        {
            schema[keyword] = value;
        }
    }
}
