using Microsoft.Extensions.Logging;

namespace Hlibz.UseCases.Internal;

/// <summary>
/// Answers a use case whose work threw an exception an <see cref="IConcurrencyConflictDetector"/>
/// recognizes with the ambient <see cref="ConcurrencyConflict"/>, which any use case's result
/// accepts, and logs it. Any other exception passes through.
/// </summary>
/// <param name="detectors">The detectors.</param>
/// <param name="logger">Records each conflict, when logging is registered.</param>
internal sealed class ConcurrencyConflictFilter(
    IEnumerable<IConcurrencyConflictDetector> detectors,
    ILogger<ConcurrencyConflictFilter>? logger = null) : IUseCaseFilter
{
    private static readonly Action<ILogger, string, Exception?> LogConflict =
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(1, "ConcurrencyConflict"),
            "{UseCase} lost a race with another writer: concurrency conflict");

    private readonly IConcurrencyConflictDetector[] _detectors = [.. detectors];

    /// <inheritdoc/>
    public async ValueTask<Result> InvokeAsync(UseCaseContext context, UseCaseFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        try
        {
            return await next(context).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsConflict(exception))
        {
            if (logger is not null)
            {
                LogConflict(logger, context.UseCaseType.Name, exception);
            }

            return new ConcurrencyConflict();
        }
    }

    private bool IsConflict(Exception exception) =>
        Array.Exists(_detectors, detector => detector.IsConflict(exception));
}
