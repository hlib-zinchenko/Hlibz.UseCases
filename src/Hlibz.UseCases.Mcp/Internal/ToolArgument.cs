using System.Text.Json.Serialization.Metadata;

namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// One argument of a tool, as a call names it: read as its parameter's type with the tool's JSON
/// options, as the MCP SDK will bind it, so a value that can't be is reported rather than thrown.
/// </summary>
/// <param name="Name">The argument's published name.</param>
/// <param name="IsRequired">Whether the input schema requires it.</param>
/// <param name="TypeInfo">How its parameter's type is read; <see langword="null"/> when the JSON
/// options have no metadata for it, and the SDK is left to bind it.</param>
/// <param name="Schema">Its schema in the input schema, which the messages describe.</param>
internal sealed record ToolArgument(string Name, bool IsRequired, JsonTypeInfo? TypeInfo, JsonObject? Schema)
{
    /// <summary>
    /// The message of a required argument, or a required property inside one, the call leaves out.
    /// </summary>
    public const string MissingMessage = "The argument is required.";

    /// <summary>Reads a value given for the argument.</summary>
    /// <param name="value">The value.</param>
    /// <returns>
    /// Where it can't be read (the argument's name, then the path inside it) and what was
    /// expected there: each required property an object leaves out, or the one value that can't
    /// be read; empty when it can be.
    /// </returns>
    public IReadOnlyList<(string Key, string Message)> Read(JsonElement value)
    {
        if (TypeInfo is null)
        {
            return [];
        }

        try
        {
            _ = JsonSerializer.Deserialize(value, TypeInfo);
            return [];
        }
        catch (JsonException exception)
        {
            string path = exception.Path is ['$', .. string rest] ? rest : string.Empty;
            IReadOnlyList<string> missing = MissingProperties.At(value, TypeInfo, path);
            return missing.Count == 0
                ? [(Name + path, ArgumentExpectations.Describe(Schema, path))]
                : [.. missing.Select(property => ($"{Name}{path}.{property}", MissingMessage))];
        }
        catch (Exception exception) when (exception is FormatException or OverflowException)
        {
            return [(Name, ArgumentExpectations.Describe(Schema, string.Empty))];
        }
    }
}
