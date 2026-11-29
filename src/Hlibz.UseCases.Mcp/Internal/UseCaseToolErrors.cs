namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// Gives each tool <see cref="UseCaseToolsBuilderExtensions.WithUseCaseTools"/> registered the
/// errors of the use case it runs (<see cref="IUseCaseCatalog.ErrorsOf"/>): its first parameter
/// that is a use case handler's interface.
/// </summary>
/// <param name="catalog">The use cases.</param>
/// <param name="registry">The tools.</param>
internal sealed class UseCaseToolErrors(IUseCaseCatalog catalog, UseCaseToolRegistry registry) : IToolErrorSource
{
    /// <inheritdoc/>
    public IEnumerable<Type> ErrorsOf(McpServerTool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        return registry.Find(tool.ProtocolTool.Name) is { } method && UseCaseOf(catalog, method) is { } useCase
            ? catalog.ErrorsOf(useCase)
            : [];
    }

    /// <summary>Gets the use case a tool method runs.</summary>
    /// <param name="catalog">The use cases.</param>
    /// <param name="method">The tool method.</param>
    /// <returns>The use case, or <see langword="null"/> when it runs none.</returns>
    internal static UseCaseDescriptor? UseCaseOf(IUseCaseCatalog catalog, MethodInfo method) =>
        method
            .GetParameters()
            .Select(static parameter => parameter.ParameterType)
            .Where(static type => type.IsInterface
                                  && type != typeof(IUseCaseHandler)
                                  && typeof(IUseCaseHandler).IsAssignableFrom(type))
            .Select(type => catalog.UseCases.FirstOrDefault(useCase => type.IsAssignableFrom(useCase.HandlerType)))
            .FirstOrDefault(static useCase => useCase is not null);
}
