using System.Text.Json.Serialization.Metadata;

namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// Finds the required properties an object inside an argument leaves out. System.Text.Json reports
/// them at the object's own path, which alone would say that an object was expected where one was
/// given.
/// </summary>
internal static class MissingProperties
{
    /// <summary>Lists the required properties a value leaves out.</summary>
    /// <param name="failed">The value that couldn't be read.</param>
    /// <returns>Their published names; empty when it isn't an object, or it has them all.</returns>
    public static IReadOnlyList<string> Of(FailedValue failed)
    {
        if (failed.Type is not { } declared || failed.Value.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        JsonTypeInfo type = ReadTypes.Chosen(failed.Value, declared);
        if (type.Kind != JsonTypeInfoKind.Object)
        {
            return [];
        }

        HashSet<string> given = new(
            failed.Value.EnumerateObject().Select(static property => property.Name),
            ReadTypes.NameComparer(type));
        return
        [
            .. type.Properties
                .Where(property => property.IsRequired && !given.Contains(property.Name))
                .Select(static property => property.Name),
        ];
    }
}
