namespace Hlibz.UseCases;

/// <summary>
/// Every use case registered with
/// <see cref="UseCaseServiceCollectionExtensions.AddUseCases"/>, for adapters that describe them
/// to the outside world (an OpenAPI document, MCP tool schemas). A singleton.
/// </summary>
public interface IUseCaseCatalog
{
    /// <summary>
    /// Gets every registered use case, in registration order.
    /// </summary>
    IReadOnlyList<UseCaseDescriptor> UseCases { get; }

    /// <summary>
    /// Finds a use case by its type.
    /// </summary>
    /// <param name="useCaseType">The use case type.</param>
    /// <returns>The use case, or <see langword="null"/> when none is registered.</returns>
    UseCaseDescriptor? Find(Type useCaseType);

    /// <summary>
    /// Gets every error a use case can fail with: the errors its handler declares (its error
    /// set's, <see cref="ErrorSetDescriptor.For(Type)"/>), <see cref="ValidationFailed"/> when it
    /// has a rule to break, and the ambient errors the registered filters declare for it
    /// (<see cref="UseCaseServiceCollectionExtensions.AddUseCaseFilter{TFilter}(IServiceCollection, Func{UseCaseDescriptor, IEnumerable{Type}})"/>),
    /// each once, in that order.
    /// </summary>
    /// <param name="useCase">The use case.</param>
    /// <returns>The error types, all subtypes of <see cref="Error"/>.</returns>
    /// <exception cref="InvalidOperationException">
    /// A filter declared a type that isn't an <see cref="AmbientError"/>.
    /// </exception>
    IReadOnlyList<Type> ErrorsOf(UseCaseDescriptor useCase);
}
