using System.Text;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// The value inside an argument that System.Text.Json couldn't read, found by following the path
/// it reports.
/// </summary>
/// <param name="Path">Its path, with each item's real position in its array.</param>
/// <param name="Value">The value; meaningless without <paramref name="Type"/>.</param>
/// <param name="Type">How it is read; <see langword="null"/> when the path can't be followed, or
/// a converter of its own reads it.</param>
internal readonly record struct FailedValue(string Path, JsonElement Value, JsonTypeInfo? Type)
{
    /// <summary>Follows a path to the value.</summary>
    /// <param name="argument">The argument's value.</param>
    /// <param name="typeInfo">How the argument is read.</param>
    /// <param name="path">The path inside it, as a <see cref="JsonException.Path"/> after its
    /// <c>$</c>; empty for the argument itself.</param>
    /// <returns>The value. From where the path can't be followed, its path is the one given.</returns>
    public static FailedValue At(JsonElement argument, JsonTypeInfo typeInfo, string path)
    {
        if (ArgumentPath.Parse(path) is not { } segments)
        {
            return new FailedValue(path, argument, null);
        }

        JsonElement value = argument;
        JsonTypeInfo? type = ReadTypes.Of(typeInfo.Type, typeInfo.Options);
        JsonNumberHandling? numbers = null;
        StringBuilder followed = new();
        foreach (ArgumentPath.Segment segment in segments)
        {
            type = type is null ? null : ReadTypes.Chosen(value, type);
            if (segment.Name is { } name)
            {
                numbers = type is null ? null : ReadTypes.NumbersOf(type, name, numbers);
                type = type is not null
                    && value.ValueKind == JsonValueKind.Object
                    && value.TryGetProperty(name, out value)
                        ? ReadTypes.OfProperty(type, name)
                        : null;
                followed.Append(ArgumentPath.To(name));
            }
            else
            {
                int? position = type is null ? null : PositionOf(value, type, segment.Index, numbers);
                value = position is { } found ? value[found] : value;
                type = position is null ? null : ReadTypes.Of(type!.ElementType, type.Options);
                followed.Append(ArgumentPath.To(position ?? segment.Index));
            }
        }

        return new FailedValue(followed.ToString(), value, type);
    }

    // The position in the array of the item a path reports. System.Text.Json reports how many items
    // the collection had by then: fewer than it read for a set given an item twice, more for a
    // collection that had items of its own. The item there can be read then, so the one that can't
    // be is looked for. Null when there is no such item.
    private static int? PositionOf(JsonElement array, JsonTypeInfo type, int reported, JsonNumberHandling? numbers)
    {
        if (array.ValueKind != JsonValueKind.Array
            || type.ElementType is not { } elementType
            || !type.Options.TryGetTypeInfo(elementType, out JsonTypeInfo? item))
        {
            return null;
        }

        int length = array.GetArrayLength();
        int? kept = reported < length ? reported : null;

        // Read alone, a number would miss the handling its collection's property gives it.
        if ((numbers is not null && item.Kind != JsonTypeInfoKind.Object)
            || (kept is not null && !CanRead(array[reported], item)))
        {
            return kept;
        }

        int position = array.EnumerateArray().TakeWhile(value => CanRead(value, item)).Count();
        return position < length ? position : kept;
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
