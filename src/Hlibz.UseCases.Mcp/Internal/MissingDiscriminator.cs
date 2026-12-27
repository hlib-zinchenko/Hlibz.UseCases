using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// Finds the object inside an argument that doesn't say which derived type of an abstract one it
/// is. System.Text.Json throws a <see cref="NotSupportedException"/> for it, as for a type it can
/// never read, though the call can fix this one.
/// </summary>
internal static class MissingDiscriminator
{
    /// <summary>Finds the first such object.</summary>
    /// <param name="value">The argument's value.</param>
    /// <param name="typeInfo">How the argument is read.</param>
    /// <returns>The path of its discriminator inside the argument, and what is expected there;
    /// <see langword="null"/> when there is none.</returns>
    public static (string Path, string Message)? Find(JsonElement value, JsonTypeInfo typeInfo) =>
        Find(value, ReadTypes.Of(typeInfo.Type, typeInfo.Options), string.Empty);

    private static (string Path, string Message)? Find(JsonElement value, JsonTypeInfo? declared, string path)
    {
        if (declared is null)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            JsonTypeInfo? item = ReadTypes.Of(declared.ElementType, declared.Options);
            return value.EnumerateArray()
                .Select((element, index) => Find(element, item, path + ArgumentPath.To(index)))
                .FirstOrDefault(static found => found is not null);
        }

        if (value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        JsonTypeInfo type = ReadTypes.Chosen(value, declared);
        if (type == declared && type is { Type.IsAbstract: true, PolymorphismOptions: { } polymorphism })
        {
            string name = polymorphism.TypeDiscriminatorPropertyName;
            return (path + ArgumentPath.To(name), Message(name, polymorphism));
        }

        return value.EnumerateObject()
            .Select(property => Find(
                property.Value,
                ReadTypes.OfProperty(type, property.Name),
                path + ArgumentPath.To(property.Name)))
            .FirstOrDefault(static found => found is not null);
    }

    private static string Message(string name, JsonPolymorphismOptions polymorphism)
    {
        IEnumerable<object> discriminators = polymorphism.DerivedTypes
            .Select(static derived => derived.TypeDiscriminator)
            .OfType<object>();
        return $"The property {name} must come first and be one of: {string.Join(", ", discriminators)}.";
    }
}
