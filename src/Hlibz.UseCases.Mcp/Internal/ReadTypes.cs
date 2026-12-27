using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// Which type System.Text.Json reads each value inside an argument as, so that what the type
/// requires can be compared with what the value has.
/// </summary>
internal static class ReadTypes
{
    /// <summary>How a type is read; a nullable struct is read as the struct, which has the
    /// properties.</summary>
    /// <param name="type">The type.</param>
    /// <param name="options">The JSON options.</param>
    /// <returns>Its metadata; <see langword="null"/> when the options have none.</returns>
    public static JsonTypeInfo? Of(Type? type, JsonSerializerOptions options) =>
        type is not null && options.TryGetTypeInfo(Nullable.GetUnderlyingType(type) ?? type, out JsonTypeInfo? typeInfo)
            ? typeInfo
            : null;

    /// <summary>How the value under a name in an object is read.</summary>
    /// <param name="type">How the object is read.</param>
    /// <param name="name">The name, as the object writes it.</param>
    /// <returns>The metadata; <see langword="null"/> when the type has no such property, or reads
    /// it by a converter of its own: what its type requires says nothing then.</returns>
    public static JsonTypeInfo? OfProperty(JsonTypeInfo type, string name)
    {
        if (type.Kind == JsonTypeInfoKind.Dictionary)
        {
            return Of(type.ElementType, type.Options);
        }

        StringComparer comparer = NameComparer(type);
        JsonPropertyInfo? found = type.Properties.FirstOrDefault(property => comparer.Equals(property.Name, name));
        return found is { CustomConverter: null } ? Of(found.PropertyType, type.Options) : null;
    }

    /// <summary>The derived type an object's discriminator chooses.</summary>
    /// <param name="value">The object.</param>
    /// <param name="declared">How the type declared for it is read.</param>
    /// <returns>How the derived type is read, or <paramref name="declared"/> when no
    /// discriminator chooses one.</returns>
    public static JsonTypeInfo Chosen(JsonElement value, JsonTypeInfo declared)
    {
        if (declared.PolymorphismOptions is not { } polymorphism
            || value.ValueKind != JsonValueKind.Object
            || Discriminator(value, polymorphism, declared.Options) is not { } discriminator)
        {
            return declared;
        }

        Type? derived = polymorphism.DerivedTypes
            .FirstOrDefault(derived => Matches(discriminator, derived.TypeDiscriminator))
            .DerivedType;
        return Of(derived, declared.Options) ?? declared;
    }

    /// <summary>Compares names as an object's properties are looked up.</summary>
    /// <param name="type">How the object is read.</param>
    /// <returns>The comparer.</returns>
    public static StringComparer NameComparer(JsonTypeInfo type) =>
        type.Options.PropertyNameCaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    // Unless the options allow it anywhere, only other metadata ($id) can come before it.
    private static JsonElement? Discriminator(
        JsonElement value,
        JsonPolymorphismOptions polymorphism,
        JsonSerializerOptions options)
    {
        foreach (JsonProperty property in value.EnumerateObject())
        {
            if (property.NameEquals(polymorphism.TypeDiscriminatorPropertyName))
            {
                return property.Value;
            }

            if (!options.AllowOutOfOrderMetadataProperties && property.Name is not ['$', ..])
            {
                return null;
            }
        }

        return null;
    }

    private static bool Matches(JsonElement given, object? discriminator) => discriminator switch
    {
        string text => given.ValueKind == JsonValueKind.String && given.ValueEquals(text),
        int number => given.ValueKind == JsonValueKind.Number && given.TryGetInt32(out int value) && value == number,
        _ => false,
    };
}
