using System.Buffers;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Hlibz.UseCases.Mcp.Internal;

/// <summary>
/// Reads and writes a path inside an argument, as a <see cref="JsonException.Path"/> gives it
/// after its <c>$</c>: <c>.city_id</c>, <c>.items[0]</c>, <c>.by_city['New York']</c>; empty for
/// the argument itself.
/// </summary>
internal static partial class ArgumentPath
{
    // The characters for which System.Text.Json quotes a name.
    private static readonly SearchValues<char> Quoted =
        SearchValues.Create("$. '/\"[]()\t\n\r\f\b\\\u0085\u2028\u2029");

    /// <summary>Splits a path into its steps.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The steps; <see langword="null"/> when it isn't written as System.Text.Json does
    /// (a converter can report any path), such as one with an unescaped quote in a name or an
    /// index over nine digits.</returns>
    public static IReadOnlyList<Segment>? Parse(string path)
    {
        MatchCollection matches = Pattern().Matches(path);
        return matches.Sum(static match => match.Length) == path.Length
            ? [.. matches.Select(ToSegment)]
            : null;
    }

    /// <summary>Writes the step to a property.</summary>
    /// <param name="name">The property's name.</param>
    /// <returns>The step: <c>.city_id</c>, <c>['New York']</c>.</returns>
    public static string To(string name) =>
        name.AsSpan().ContainsAny(Quoted) ? $"['{ToEscape().Replace(name, @"\$0")}']" : $".{name}";

    /// <summary>Writes the step to an item.</summary>
    /// <param name="index">The item's index.</param>
    /// <returns>The step: <c>[0]</c>.</returns>
    public static string To(int index) => string.Create(CultureInfo.InvariantCulture, $"[{index}]");

    private static Segment ToSegment(Match match)
    {
        if (match.Groups["index"] is { Success: true } index)
        {
            return new Segment(null, int.Parse(index.ValueSpan, CultureInfo.InvariantCulture));
        }

        return new Segment(
            match.Groups["quoted"] is { Success: true } quoted
                ? Escaped().Replace(quoted.Value, "${character}")
                : match.Groups["name"].Value,
            0);
    }

    [GeneratedRegex(
        @"\.(?<name>[^.\[]+)|\[(?<index>[0-9]{1,9})\]|\['(?<quoted>([^'\\]|\\['\\])*)'\]",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture)]
    private static partial Regex Pattern();

    [GeneratedRegex(@"\\(?<character>['\\])", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture)]
    private static partial Regex Escaped();

    [GeneratedRegex(@"['\\]", RegexOptions.CultureInvariant)]
    private static partial Regex ToEscape();

    /// <summary>One step of a path: a property's name, or an item's index.</summary>
    /// <param name="Name">The property's name; <see langword="null"/> for an item.</param>
    /// <param name="Index">The item's index, when it is one.</param>
    internal readonly record struct Segment(string? Name, int Index);
}
