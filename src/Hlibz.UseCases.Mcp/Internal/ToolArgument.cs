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
    /// <summary>The message of a required argument the call leaves out.</summary>
    public const string MissingMessage = "The argument is required.";

    /// <summary>Reads a value given for the argument.</summary>
    /// <param name="value">The value.</param>
    /// <returns>
    /// Where it can't be read (the argument's name, then the path inside it) and what was
    /// expected there: each required property an object leaves out, the discriminator an
    /// abstract type needs, or the one value that can't be read; empty when it can be.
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
            FailedValue failed = FailedValue.At(value, TypeInfo, path);
            IReadOnlyList<string> missing = MissingProperties.Of(failed);
            return missing.Count == 0
                ? [(Name + failed.Path, ArgumentExpectations.Describe(Schema, failed.Path))]
                : [.. missing.Select(property => (Name + failed.Path + ArgumentPath.To(property), MissingPropertyMessage(property)))];
        }
        catch (NotSupportedException) when (MissingDiscriminator.Find(value, TypeInfo) is { } discriminator)
        {
            return [(Name + discriminator.Path, discriminator.Message)];
        }
        catch (Exception exception) when (exception is FormatException or OverflowException)
        {
            return [(Name, ArgumentExpectations.Describe(Schema, string.Empty))];
        }
    }

    // Names the property as the serializer reads it: Hlibz.Results.Mcp puts the error's key through
    // the naming policy, which rewrites a [JsonPropertyName] into a name the call can't use.
    private static string MissingPropertyMessage(string property) => $"The property {property} is required.";
}
