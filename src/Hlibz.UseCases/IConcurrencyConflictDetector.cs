namespace Hlibz.UseCases;

/// <summary>
/// Recognizes the exceptions that mean a use case's write lost a race with another writer (an
/// optimistic concurrency check that failed, a serialization failure), for the filter
/// <see cref="UseCaseServiceCollectionExtensions.AddConcurrencyConflictFilter(IServiceCollection)"/>
/// registers. Implement it where the persistence lives, so the use cases stay free of it.
/// </summary>
/// <example>
/// <code>
/// internal sealed class EfCoreConflicts : IConcurrencyConflictDetector
/// {
///     public bool IsConflict(Exception exception) =&gt; exception is DbUpdateConcurrencyException;
/// }
/// </code>
/// </example>
public interface IConcurrencyConflictDetector
{
    /// <summary>
    /// Determines whether an exception thrown while handling a use case is a lost race.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    bool IsConflict(Exception exception);
}
