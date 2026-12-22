// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Axiotypic.Sql.Deployment;

/// <summary>
/// A release's version, for ordering. It has two to four numbers and an optional prerelease label, and it orders by
/// the rules of Semantic Versioning: missing numbers count as zero, and a prerelease comes before its release.
/// </summary>
internal sealed partial class ReleaseVersion : IComparable<ReleaseVersion>
{
    internal const string Pattern = @"\d{1,9}(?:\.\d{1,9}){1,3}(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?";

    private readonly int[] _numbers;
    private readonly string[] _labels;

    private ReleaseVersion(int[] numbers, string[] labels)
    {
        _numbers = numbers;
        _labels = labels;
    }

    /// <summary>Reads the version a tag names, or returns <see langword="null"/> when it names none.</summary>
    public static ReleaseVersion? TryParseTag(string tag, string prefix) =>
        tag.StartsWith(prefix, StringComparison.Ordinal) && VersionPattern().Match(tag[prefix.Length..]) is { Success: true } match
            ? new ReleaseVersion(
                [.. match.Groups["numbers"].Value.Split('.').Select(number => int.Parse(number, NumberStyles.None, CultureInfo.InvariantCulture))],
                match.Groups["label"].Success ? match.Groups["label"].Value.Split('.') : [])
            : null;

    public int CompareTo(ReleaseVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        for (var index = 0; index < 4; index++)
        {
            var order = _numbers.ElementAtOrDefault(index).CompareTo(other._numbers.ElementAtOrDefault(index));
            if (order is not 0)
            {
                return order;
            }
        }

        if (_labels.Length is 0 || other._labels.Length is 0)
        {
            // A release follows its own prereleases.
            return other._labels.Length.CompareTo(_labels.Length);
        }

        foreach (var (left, right) in _labels.Zip(other._labels))
        {
            var leftNumeric = left.All(char.IsAsciiDigit);
            var rightNumeric = right.All(char.IsAsciiDigit);
            var order = leftNumeric && rightNumeric ? CompareNumbers(left, right)
                : leftNumeric != rightNumeric ? (leftNumeric ? -1 : 1)
                : string.CompareOrdinal(left, right);
            if (order is not 0)
            {
                return order;
            }
        }

        return _labels.Length.CompareTo(other._labels.Length);
    }

    // A label's number can be longer than any integer type holds.
    private static int CompareNumbers(string left, string right)
    {
        var (leftDigits, rightDigits) = (left.TrimStart('0'), right.TrimStart('0'));
        return leftDigits.Length != rightDigits.Length
            ? leftDigits.Length.CompareTo(rightDigits.Length)
            : string.CompareOrdinal(leftDigits, rightDigits);
    }

    [GeneratedRegex(@"\A(?<numbers>\d{1,9}(?:\.\d{1,9}){1,3})(?:-(?<label>[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
