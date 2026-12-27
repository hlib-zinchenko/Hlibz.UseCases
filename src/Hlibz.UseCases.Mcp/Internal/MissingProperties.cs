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
    /// <returns>Their published names; empty when there is no object at the path, or it has them
    /// all.</returns>
    public static IReadOnlyList<string> At(JsonElement value, JsonTypeInfo typeInfo, string path)
    {
        if (ArgumentPath.Parse(path) is not { } segments)
        {
            return [];
        }

        JsonElement current = value;
        JsonTypeInfo? type = typeInfo;
        foreach (ArgumentPath.Segment segment in segments)
        {
            if (!TryStep(ref current, ref type, segment))
            {
                return [];
            }
        }

        if (type is not { Kind: JsonTypeInfoKind.Object } || current.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        HashSet<string> given = new(
            current.EnumerateObject().Select(static property => property.Name),
            Comparer(type));
        return
        [
            .. type.Properties
                .Where(property => property.IsRequired && !given.Contains(property.Name))
                .Select(static property => property.Name),
        ];
    }

    private static bool TryStep(ref JsonElement value, ref JsonTypeInfo? type, ArgumentPath.Segment segment)
    {
        if (type is null)
        {
            return false;
        }

        Type? next;
        if (segment.Name is { } name)
        {
            if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(name, out value))
            {
                return false;
            }

            StringComparer comparer = Comparer(type);
            next = type.Kind == JsonTypeInfoKind.Dictionary
                ? type.ElementType
                : type.Properties.FirstOrDefault(property => comparer.Equals(property.Name, name))?.PropertyType;
        }
        else
        {
            if (value.ValueKind != JsonValueKind.Array || segment.Index >= value.GetArrayLength())
            {
                return false;
            }

            value = value[segment.Index];
            next = type.ElementType;
        }

        return next is not null && type.Options.TryGetTypeInfo(next, out type);
    }

    private static StringComparer Comparer(JsonTypeInfo type) =>
        type.Options.PropertyNameCaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
