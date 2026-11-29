namespace Hlibz.UseCases.Internal;

/// <summary>
/// A detector recognizing conflicts by a predicate.
/// </summary>
/// <param name="isConflict">Whether an exception is a conflict.</param>
internal sealed class DelegateConcurrencyConflictDetector(Func<Exception, bool> isConflict)
    : IConcurrencyConflictDetector
{
    /// <inheritdoc/>
    public bool IsConflict(Exception exception) => isConflict(exception);
}
