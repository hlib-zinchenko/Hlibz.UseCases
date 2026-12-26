using System.Collections.Concurrent;

namespace Hlibz.UseCases.Internal;

/// <summary>
/// The validation attributes and display names of properties and types, read once each.
/// <c>GetCustomAttributes</c> creates new attribute instances on every call, and validation runs
/// for every use case handled.
/// </summary>
/// <remarks>
/// A property's attributes are its own (inherited ones included) plus those on the matching
/// parameter of the first public constructor that has one (case-insensitive), which is where a
/// positional record's attributes land: the same lookup as Microsoft.Extensions.Validation.
/// </remarks>
internal static class RuleAttributes
{
    private const BindingFlags DeclaredInstance =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly;

    private static readonly ConcurrentDictionary<(Type Type, string Name), PropertyRules>
        Properties = new();

    private static readonly ConcurrentDictionary<Type, RuleSet> Types = new();

    /// <summary>
    /// Gets a property's validation attributes and display name.
    /// </summary>
    /// <param name="property">The property.</param>
    /// <returns>Its rules.</returns>
    public static PropertyRules For(ValidatableProperty property) =>
        Properties.GetOrAdd(
            (property.DeclaringType, property.Name),
            static (_, value) => Read(value.DeclaringType, value.Name),
            property);

    /// <summary>
    /// Gets a type's own validation attributes (inherited ones included).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The attributes; empty when there are none.</returns>
    public static RuleSet For(Type type) =>
        Types.GetOrAdd(type, static key => RuleSet.Of(key.GetCustomAttributes<ValidationAttribute>(inherit: true)));

    private static PropertyRules Read(
        [DynamicallyAccessedMembers(ValidatableProperty.Members)] Type declaringType,
        string name)
    {
        List<ValidationAttribute> attributes = [];
        DisplayAttribute? display = null;

        PropertyInfo? property = declaringType.GetProperty(name, DeclaredInstance);
        if (property is not null)
        {
            attributes.AddRange(property.GetCustomAttributes<ValidationAttribute>(inherit: true));
            display = property.GetCustomAttribute<DisplayAttribute>(inherit: true);
        }

        ParameterInfo? parameter = declaringType.GetConstructors()
            .Select(constructor => constructor.GetParameters().FirstOrDefault(
                candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault(candidate => candidate is not null);
        if (parameter is not null)
        {
            attributes.AddRange(parameter.GetCustomAttributes<ValidationAttribute>(inherit: true));
            display ??= parameter.GetCustomAttribute<DisplayAttribute>(inherit: true);
        }

        return new PropertyRules(
            RuleSet.Of(attributes),
            attributes.OfType<RequiredAttribute>().FirstOrDefault(),
            display);
    }
}

/// <summary>
/// A property's validation attributes and display name.
/// </summary>
/// <param name="Attributes">
/// Every validation attribute, <see cref="Required"/> included: none means no rule at all.
/// </param>
/// <param name="Required">The <see cref="RequiredAttribute"/>, checked first, if any.</param>
/// <param name="Display">The <see cref="DisplayAttribute"/> naming it in messages, if any.</param>
internal sealed record PropertyRules(
    RuleSet Attributes,
    RequiredAttribute? Required,
    DisplayAttribute? Display);

/// <summary>
/// The validation attributes of a property or a type, split once by how they run.
/// </summary>
/// <param name="Synchronous">The synchronous ones, in declaration order.</param>
/// <param name="Asynchronous">The asynchronous ones, which run once the others passed.</param>
internal sealed record RuleSet(
    ValidationAttribute[] Synchronous,
    AsyncValidationAttribute[] Asynchronous)
{
    private static readonly RuleSet None = new([], []);

    /// <summary>
    /// Gets a value indicating whether there is nothing to run.
    /// </summary>
    public bool IsEmpty => Synchronous.Length == 0 && Asynchronous.Length == 0;

    /// <summary>
    /// Splits <paramref name="attributes"/>.
    /// </summary>
    /// <param name="attributes">The attributes, in declaration order.</param>
    /// <returns>The set.</returns>
    public static RuleSet Of(IEnumerable<ValidationAttribute> attributes)
    {
        ValidationAttribute[] all = [.. attributes];
        return all.Length == 0
            ? None
            : new RuleSet(
                [.. all.Where(static attribute => attribute is not AsyncValidationAttribute)],
                [.. all.OfType<AsyncValidationAttribute>()]);
    }
}
