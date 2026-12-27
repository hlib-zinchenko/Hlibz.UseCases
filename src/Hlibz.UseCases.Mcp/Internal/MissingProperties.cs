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
        JsonTypeInfo? type = TypeInfoOf(typeInfo.Type, typeInfo.Options);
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

            next = type.Kind == JsonTypeInfoKind.Dictionary ? type.ElementType : PropertyType(type, name);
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

        type = next is null ? null : TypeInfoOf(next, type.Options);
        return type is not null;
    }

    // Null for a property read by a converter of its own: what its type requires says nothing then.
    private static Type? PropertyType(JsonTypeInfo type, string name)
    {
        StringComparer comparer = Comparer(type);
        JsonPropertyInfo? found = type.Properties.FirstOrDefault(property => comparer.Equals(property.Name, name));
        return found is { CustomConverter: null } ? found.PropertyType : null;
    }

    // A nullable struct is read as the struct, which has the properties.
    private static JsonTypeInfo? TypeInfoOf(Type type, JsonSerializerOptions options) =>
        options.TryGetTypeInfo(Nullable.GetUnderlyingType(type) ?? type, out JsonTypeInfo? typeInfo) ? typeInfo : null;

    private static StringComparer Comparer(JsonTypeInfo type) =>
        type.Options.PropertyNameCaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
