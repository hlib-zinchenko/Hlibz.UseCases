namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// Every tool <see cref="UseCaseToolsBuilderExtensions.WithUseCaseTools"/> registered, by name.
/// One per service collection, filled while services are registered.
/// </summary>
internal sealed class UseCaseToolRegistry
{
    private readonly Dictionary<string, MethodInfo> _methods = new(StringComparer.Ordinal);

    /// <summary>Adds a tool.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="method">Its method.</param>
    /// <exception cref="InvalidOperationException">Another tool has the name.</exception>
    public void Add(string name, MethodInfo method)
    {
        if (_methods.TryGetValue(name, out MethodInfo? existing))
        {
            if (existing == method)
            {
                return;
            }

            throw new InvalidOperationException(
                $"Two tools are named '{name}': {existing.DeclaringType}.{existing.Name} and "
                + $"{method.DeclaringType}.{method.Name}.");
        }

        _methods.Add(name, method);
    }

    /// <summary>Finds a tool's method.</summary>
    /// <param name="name">The tool's name.</param>
    /// <returns>The method, or <see langword="null"/> for a tool registered some other way.</returns>
    public MethodInfo? Find(string name) => _methods.GetValueOrDefault(name);
}
