using System.Collections;
using System.Globalization;
using System.Text;

namespace Hlibz.UseCases.Internal;

/// <summary>
/// Validates a value against its DataAnnotations rules, walking the tables the source generator
/// wrote. The order and the error keys follow Microsoft.Extensions.Validation (the engine behind
/// ASP.NET Core's <c>AddValidation()</c>), so a use case fails the same way in either place.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Each property: <see cref="RequiredAttribute"/> first, and nothing else when it fails;
/// then the other attributes; then the value itself, item by item for a collection
/// (<c>Costs[0]</c>), each validated as its runtime type when that type has a rule.</item>
/// <item>Then, only when no property failed: the type's own attributes, and only when those
/// passed too, <see cref="IValidatableObject"/>.</item>
/// <item>A property's errors are keyed by its path; a type attribute's or an
/// <see cref="IValidatableObject"/> result's by the path plus each member name it gives, or by
/// the object's path when it names none: <c>""</c> for the use case itself (as
/// Microsoft.Extensions.Validation does since 11.0.1; 11.0.0 keyed an
/// <see cref="IValidatableObject"/> one by <c>""</c> wherever the object sat).</item>
/// <item>On .NET 11, <c>AsyncValidationAttribute</c>s run only after the synchronous ones passed,
/// one at a time, stopping at the first failure, and <c>IAsyncValidatableObject</c> is used when
/// implemented.</item>
/// <item>Messages are the attributes' own: there is no localization. A property is named in them
/// by its <see cref="DisplayAttribute"/>, else by
/// <see cref="UseCaseValidationOptions.DisplayNamePolicy"/> when set, else as declared.</item>
/// </list>
/// Most use cases are valid, so what only a failure needs is made when one is reported: paths are kept
/// as segments, and a <see cref="ValidationContext"/> exists only where a rule runs.
/// </remarks>
internal sealed class ValidationEngine
{
    private readonly UseCaseRegistry _registry;
    private readonly int _maxDepth;
    private readonly JsonNamingPolicy? _displayNamePolicy;

    /// <summary>
    /// Initializes a new instance of the <see cref="ValidationEngine"/> class.
    /// </summary>
    /// <param name="registry">The validatable types.</param>
    /// <param name="options">How deep to go before giving up, and how to name properties.</param>
    public ValidationEngine(UseCaseRegistry registry, UseCaseValidationOptions options)
    {
        _registry = registry;
        _maxDepth = options.MaxDepth;
        _displayNamePolicy = options.DisplayNamePolicy;
    }

    /// <summary>
    /// Validates <paramref name="value"/>.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="services">The services validation attributes can resolve.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The errors keyed by path, or <see langword="null"/> when there are none.</returns>
    public async ValueTask<IReadOnlyDictionary<string, string[]>?> ValidateAsync(
        object value,
        IServiceProvider? services,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!_registry.TryGetValidatableType(value.GetType(), out ValidatableType? type))
        {
            return null;
        }

        Run run = new(services, cancellationToken);
        await ValidateTypeAsync(value, type, run).ConfigureAwait(false);
        return run.Errors.Count == 0
            ? null
            : run.Errors.ToDictionary(
                static pair => pair.Key,
                static pair => pair.Value.ToArray(),
                StringComparer.Ordinal);
    }

    private static bool Failed(ValidationResult? result) =>
        result is not null && result != ValidationResult.Success;

    // Synchronous attributes first; asynchronous ones (.NET 11) only once those all passed.
    private static async ValueTask ValidateAttributesAsync(
        RuleSet attributes,
        object? value,
        ValidationContext context,
        Run run,
        bool ofType)
    {
        bool failed = false;
        foreach (ValidationAttribute attribute in attributes.Synchronous)
        {
            ValidationResult? result = attribute.GetValidationResult(value, context);
            if (Failed(result))
            {
                failed = true;
                run.Report(result!, ofType);
            }
        }

        if (failed)
        {
            return;
        }

        foreach (AsyncValidationAttribute attribute in attributes.Asynchronous)
        {
            ValidationResult? result = await attribute
                .GetValidationResultAsync(value, context, run.CancellationToken)
                .ConfigureAwait(false);
            if (Failed(result))
            {
                run.Report(result!, ofType);
                return;
            }
        }
    }

    private static async ValueTask ValidateObjectAsync(object value, ValidationContext context, Run run)
    {
        if (value is IAsyncValidatableObject asyncValidatable)
        {
            await foreach (ValidationResult result in asyncValidatable
                               .ValidateAsync(context, run.CancellationToken)
                               .ConfigureAwait(false))
            {
                ReportObjectResult(run, result);
            }

            return;
        }

        if (value is IValidatableObject validatable)
        {
            foreach (ValidationResult result in validatable.Validate(context))
            {
                ReportObjectResult(run, result);
            }
        }
    }

    private static void ReportObjectResult(Run run, ValidationResult result)
    {
        if (result != ValidationResult.Success)
        {
            run.Report(result, ofType: true);
        }
    }

    private async ValueTask ValidateTypeAsync(object value, ValidatableType type, Run run)
    {
        CheckDepth(run, type.Type.Name, property: null);
        int before = run.Errors.Count;

        for (int index = 0; index < type.Properties.Count; index++)
        {
            run.CancellationToken.ThrowIfCancellationRequested();
            await ValidatePropertyAsync(value, type.Properties[index], run).ConfigureAwait(false);
        }

        RuleSet rules = RuleAttributes.For(type.Type);
        if (run.Errors.Count > before
            || (rules.IsEmpty && value is not (IValidatableObject or IAsyncValidatableObject)))
        {
            return;
        }

        ValidationContext context = new(value, type.Type.Name, run.Services, items: null);
        await ValidateAttributesAsync(rules, value, context, run, ofType: true).ConfigureAwait(false);

        if (run.Errors.Count > before)
        {
            return;
        }

        await ValidateObjectAsync(value, context, run).ConfigureAwait(false);
    }

    private async ValueTask ValidatePropertyAsync(
        object container,
        ValidatableProperty property,
        Run run)
    {
        object? value = property.GetValue(container);
        PropertyRules rules = RuleAttributes.For(property);

        // Not popped when a rule throws: the exception ends this run.
        run.Push(property.Name);
        if (rules.Attributes.IsEmpty
            || await ValidateRulesAsync(container, value, property, rules, run).ConfigureAwait(false))
        {
            CheckDepth(run, property.DeclaringType.Name, property.Name);
            run.Depth++;
            await ValidateValueAsync(value, property.IsCollection, run).ConfigureAwait(false);
            run.Depth--;
        }

        run.Pop();
    }

    // Whether to go on into the value: not when a required one is missing.
    private async ValueTask<bool> ValidateRulesAsync(
        object container,
        object? value,
        ValidatableProperty property,
        PropertyRules rules,
        Run run)
    {
        string displayName = rules.Display?.GetName()
            ?? _displayNamePolicy?.ConvertName(property.Name)
            ?? property.Name;
        ValidationContext context = new(container, displayName, run.Services, items: null)
        {
            MemberName = property.Name,
        };

        if (rules.Required is { } required)
        {
            ValidationResult? result = required.GetValidationResult(value, context);
            if (Failed(result))
            {
                run.Report(result!, ofType: false);
                return false;
            }
        }

        await ValidateAttributesAsync(rules.Attributes, value, context, run, ofType: false).ConfigureAwait(false);
        return true;
    }

    private async ValueTask ValidateValueAsync(object? value, bool isCollection, Run run)
    {
        if (isCollection && value is IEnumerable items)
        {
            int index = 0;
            foreach (object? item in items)
            {
                if (item is not null
                    && _registry.TryGetValidatableType(item.GetType(), out ValidatableType? itemType))
                {
                    run.Push(index);
                    await ValidateTypeAsync(item, itemType, run).ConfigureAwait(false);
                    run.Pop();
                }

                index++;
            }
        }
        else if (value is not null
                 && _registry.TryGetValidatableType(value.GetType(), out ValidatableType? valueType))
        {
            await ValidateTypeAsync(value, valueType, run).ConfigureAwait(false);
        }
    }

    private void CheckDepth(Run run, string type, string? property)
    {
        if (run.Depth >= _maxDepth)
        {
            string where = property is null ? type : $"{type}.{property}";
            throw new InvalidOperationException(
                $"Maximum validation depth of {_maxDepth} exceeded at '{run.Path()}' in '{where}'. "
                + "This is likely caused by a circular reference in the object graph. Raise "
                + "UseCaseValidationOptions.MaxDepth if deeper validation is required.");
        }
    }

    /// <summary>
    /// One validation: where it is, and what it found.
    /// </summary>
    private sealed class Run(IServiceProvider? services, CancellationToken cancellationToken)
    {
        // From the use case to where the validation is: a property's name, or an item's index.
        private readonly List<(string? Name, int Index)> _segments = [];

        public IServiceProvider? Services { get; } = services;

        public CancellationToken CancellationToken { get; } = cancellationToken;

        public Dictionary<string, List<string>> Errors { get; } = new(StringComparer.Ordinal);

        public int Depth { get; set; }

        public void Push(string property) => _segments.Add((property, 0));

        public void Push(int index) => _segments.Add((null, index));

        public void Pop() => _segments.RemoveAt(_segments.Count - 1);

        /// <summary>
        /// Builds the path to where the validation is, such as <c>Costs[0].Value</c>.
        /// </summary>
        /// <returns>The path; empty at the use case itself.</returns>
        public string Path()
        {
            StringBuilder path = new();
            foreach ((string? name, int index) in _segments)
            {
                if (name is null)
                {
                    path.Append('[').Append(index.ToString(CultureInfo.InvariantCulture)).Append(']');
                }
                else
                {
                    path.Append(path.Length == 0 ? string.Empty : ".").Append(name);
                }
            }

            return path.ToString();
        }

        /// <summary>
        /// Adds a failure found where the validation is.
        /// </summary>
        /// <param name="result">The failure; ignored when it has no message.</param>
        /// <param name="ofType">
        /// Whether a rule of the object itself found it, whose result can name its members, rather
        /// than a rule of a property.
        /// </param>
        public void Report(ValidationResult result, bool ofType)
        {
            if (result.ErrorMessage is not { } message)
            {
                return;
            }

            string path = Path();
            bool named = false;
            foreach (string member in ofType ? result.MemberNames : [])
            {
                named = true;
                Add(path.Length == 0 ? member : $"{path}.{member}", message);
            }

            if (!named)
            {
                Add(path, message);
            }
        }

        private void Add(string key, string message)
        {
            if (!Errors.TryGetValue(key, out List<string>? messages))
            {
                messages = [];
                Errors.Add(key, messages);
            }

            messages.Add(message);
        }
    }
}
