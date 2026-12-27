using System.Globalization;
using System.Text.RegularExpressions;

namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// Reads a path inside an argument, as a <see cref="JsonException.Path"/> gives it after its
/// <c>$</c>: <c>.city_id</c>, <c>.items[0]</c>; empty for the argument itself.
/// </summary>
internal static partial class ArgumentPath
{
    /// <summary>Splits a path into its steps.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The steps; <see langword="null"/> when it has a quoted name or an index over nine
    /// digits (a converter can report any path), which aren't followed.</returns>
    public static IReadOnlyList<Segment>? Parse(string path)
    {
        MatchCollection matches = Pattern().Matches(path);
        if (matches.Sum(static match => match.Length) != path.Length)
        {
            return null;
        }

        return
        [
            .. matches.Select(static match => match.Groups["name"] is { Success: true } name
                ? new Segment(name.Value, 0)
                : new Segment(null, int.Parse(match.Groups["index"].ValueSpan, CultureInfo.InvariantCulture))),
        ];
    }

    [GeneratedRegex(@"\.(?<name>[^.\[]+)|\[(?<index>[0-9]{1,9})\]", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture)]
    private static partial Regex Pattern();

    /// <summary>One step of a path: a property's name, or an item's index.</summary>
    /// <param name="Name">The property's name; <see langword="null"/> for an item.</param>
    /// <param name="Index">The item's index, when it is one.</param>
    internal readonly record struct Segment(string? Name, int Index);
}
