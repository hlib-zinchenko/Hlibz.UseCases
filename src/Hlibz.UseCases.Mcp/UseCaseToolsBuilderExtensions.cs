using Hlibz.UseCases.Mcp.Internal;

using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hlibz.UseCases.Mcp;

/// <summary>
/// Registers MCP tools that run use cases.
/// </summary>
public static class UseCaseToolsBuilderExtensions
{
    /// <summary>
    /// Registers every <see cref="McpServerToolAttribute"/> method of the
    /// <see cref="McpServerToolTypeAttribute"/> classes in <paramref name="assemblies"/>, as
    /// <c>WithToolsFromAssembly</c> would, but with what it can't take: the JSON options of
    /// <see cref="UseCaseToolOptions"/>, and schemas described as Hlibz.OpenApi describes the HTTP
    /// API (strongly-typed IDs as the value they wrap, XML summaries, every
    /// <see cref="IDescribedRule"/> and <see cref="RuleSummaryAttribute"/> as keywords and a
    /// sentence, on types, properties, record parameters and the tool's own parameters). Also
    /// registers an <see cref="IToolErrorSource"/> that gives each tool the errors its use case can
    /// fail with (<see cref="IUseCaseCatalog.ErrorsOf"/>), for Hlibz.Results.Mcp's
    /// <c>WithToolErrors</c>.
    /// </summary>
    /// <param name="builder">The MCP server builder.</param>
    /// <param name="assemblies">The assemblies holding the tools; may be called again for more.</param>
    /// <param name="configure">Changes to the default <see cref="UseCaseToolOptions"/>.</param>
    /// <returns>The same <paramref name="builder"/>, for chaining.</returns>
    /// <exception cref="InvalidOperationException">
    /// A tool method has no <see cref="McpServerToolAttribute.Name"/>, or two share one.
    /// </exception>
    /// <remarks>
    /// A tool runs a use case when one of its parameters is a use case handler's interface (the
    /// first one, when several are): that is the use case whose errors it lists. A tool that runs
    /// none lists none; add an <see cref="IToolErrorSource"/> of your own for errors that don't
    /// come from a use case.
    /// </remarks>
    public static IMcpServerBuilder WithUseCaseTools(
        this IMcpServerBuilder builder,
        IEnumerable<Assembly> assemblies,
        Action<UseCaseToolOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(assemblies);

        UseCaseToolOptions options = new();
        configure?.Invoke(options);
        UseCaseToolFactory factory = new(options);
        UseCaseToolRegistry registry = RegistryOf(builder.Services);
        foreach ((string name, MethodInfo method) in ToolMethods.In(assemblies))
        {
            registry.Add(name, method);
            builder.Services.AddSingleton(services => factory.Create(method, services));
        }

        builder.Services.TryAddEnumerable(
            ServiceDescriptor.Singleton<IToolErrorSource, UseCaseToolErrors>());
        return builder;
    }

    private static UseCaseToolRegistry RegistryOf(IServiceCollection services)
    {
        if (services.FirstOrDefault(static descriptor => descriptor.ServiceType == typeof(UseCaseToolRegistry))
                ?.ImplementationInstance is UseCaseToolRegistry existing)
        {
            return existing;
        }

        UseCaseToolRegistry registry = new();
        services.AddSingleton(registry);
        return registry;
    }
}
