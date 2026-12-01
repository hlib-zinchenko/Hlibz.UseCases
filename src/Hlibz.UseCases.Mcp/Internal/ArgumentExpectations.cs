using System.Text.RegularExpressions;

namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// Says what an argument's schema expects, for a value that can't be read: one of its
/// <c>enum</c> values, or its <c>type</c> with its <c>format</c>.
/// </summary>
internal static partial class ArgumentExpectations
{
    /// <summary>The message when the schema says nothing usable.</summary>
    public const string Unknown = "The value has the wrong type or format.";

    /// <summary>Describes what the schema at a path inside an argument expects.</summary>
    /// <param name="schema">The argument's schema.</param>
    /// <param name="path">The path inside it, as a <see cref="JsonException.Path"/> after its
    /// <c>$</c>: <c>.city_id</c>, <c>.items[0]</c>; empty for the argument itself.</param>
    /// <returns>The message.</returns>
    public static string Describe(JsonObject? schema, string path) =>
        At(schema, path) is { } found ? Expected(found) ?? Unknown : Unknown;

    // The schema at path: a property's under "properties", an item's under "items"; null when the
    // schema doesn't say (a $ref, a property it doesn't list, a quoted name).
    private static JsonObject? At(JsonObject? schema, string path) =>
        Segment().Replace(path, string.Empty).Length == 0
            ? Segment().Matches(path).Aggregate(
                schema,
                static (current, segment) => segment.Groups["name"] is { Success: true } name
                    ? current?["properties"]?[name.Value] as JsonObject
                    : current?["items"] as JsonObject)
            : null;

    private static string? Expected(JsonObject schema)
    {
        if (schema["enum"] is JsonArray values && values.Count > 0)
        {
            return $"Expected one of: {string.Join(", ", values.Where(value => value is not null).Select(Text))}.";
        }

        string[] types = schema["type"] switch
        {
            JsonValue single when single.TryGetValue(out string? type) => [type],
            JsonArray several => [.. several.OfType<JsonValue>().Select(Text)],
            _ => [],
        };
        types = [.. types.Where(type => type != "null")];
        if (types.Length == 0)
        {
            return null;
        }

        string expected = string.Join(" or ", types.Select(Article));
        return schema["format"] is JsonValue format && format.TryGetValue(out string? name)
            ? $"Expected {expected} in the {name} format."
            : $"Expected {expected}.";
    }

    private static string Article(string type) =>
        (type is ['a' or 'e' or 'i' or 'o' or 'u', ..] ? "an " : "a ") + type;

    private static string Text(JsonNode? value) =>
        value is JsonValue text && text.TryGetValue(out string? s) ? s : value?.ToJsonString() ?? "null";

    [GeneratedRegex(@"\.(?<name>[^.\[]+)|\[\d+\]", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture)]
    private static partial Regex Segment();
}
