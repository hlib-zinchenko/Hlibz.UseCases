using System.Text;
using System.Text.Json.Serialization.Metadata;

namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// Finds the required properties an object inside an argument leaves out. System.Text.Json reports
/// them at the object's own path, which alone would say that an object was expected where one was
/// given.
/// </summary>
internal static class MissingProperties
{
    /// <summary>Lists the required properties the object at a path leaves out.</summary>
    /// <param name="value">The argument's value.</param>
    /// <param name="typeInfo">How the argument is read.</param>
    /// <param name="path">The path of the object inside it, as a <see cref="JsonException.Path"/>
    /// after its <c>$</c>; empty for the argument itself.</param>
    /// <returns>Their own paths and published names; empty when there is no object at the path, or
    /// it has them all.</returns>
    public static IReadOnlyList<(string Path, string Name)> At(JsonElement value, JsonTypeInfo typeInfo, string path)
    {
        if (ArgumentPath.Parse(path) is not { } segments)
        {
            return [];
        }

        JsonElement current = value;
        JsonTypeInfo? type = ReadTypes.Of(typeInfo.Type, typeInfo.Options);
        StringBuilder found = new();
        foreach (ArgumentPath.Segment segment in segments)
        {
            if (type is null)
            {
                return [];
            }

            type = ReadTypes.Chosen(current, type);
            if (segment.Name is { } name)
            {
                if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
                {
                    return [];
                }

                type = ReadTypes.OfProperty(type, name);
                found.Append(ArgumentPath.To(name));
            }
            else
            {
                if (UnreadableItem(current, type, segment.Index) is not { } index)
                {
                    return [];
                }

                current = current[index];
                type = ReadTypes.Of(type.ElementType, type.Options);
                found.Append(ArgumentPath.To(index));
            }
        }

        return type is null
            ? []
            : [.. LeftOut(current, ReadTypes.Chosen(current, type)).Select(name => ($"{found}{ArgumentPath.To(name)}", name))];
    }

    private static IEnumerable<string> LeftOut(JsonElement value, JsonTypeInfo type)
    {
        if (type.Kind != JsonTypeInfoKind.Object || value.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        HashSet<string> given = new(
            value.EnumerateObject().Select(static property => property.Name),
            ReadTypes.NameComparer(type));
        return type.Properties
            .Where(property => property.IsRequired && !given.Contains(property.Name))
            .Select(static property => property.Name);
    }

    // The position in the array of the item a path reports. System.Text.Json reports how many items
    // the collection had by then: fewer than it read for a set given an item twice, more for a
    // collection that had items of its own. The item there can be read then, so the one that can't
    // be is looked for.
    private static int? UnreadableItem(JsonElement array, JsonTypeInfo type, int reported)
    {
        if (array.ValueKind != JsonValueKind.Array
            || type.ElementType is not { } elementType
            || !type.Options.TryGetTypeInfo(elementType, out JsonTypeInfo? item))
        {
            return null;
        }

        int length = array.GetArrayLength();
        if (reported < length && !CanRead(array[reported], item))
        {
            return reported;
        }

        int index = array.EnumerateArray().TakeWhile(value => CanRead(value, item)).Count();
        if (index < length)
        {
            return index;
        }

        return reported < length ? reported : null;
    }

    private static bool CanRead(JsonElement value, JsonTypeInfo typeInfo)
    {
        try
        {
            _ = JsonSerializer.Deserialize(value, typeInfo);
            return true;
        }
        catch (Exception exception) when (exception is JsonException or FormatException or OverflowException or NotSupportedException)
        {
            return false;
        }
    }
}
