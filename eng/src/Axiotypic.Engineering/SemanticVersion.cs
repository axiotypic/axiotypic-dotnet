// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Axiotypic.Engineering;

/// <summary>A version without build metadata, in the order that Semantic Versioning 2.0.0 gives.</summary>
internal sealed partial class SemanticVersion : IComparable<SemanticVersion>
{
    private readonly int[] _numbers;
    private readonly string[] _labels;

    private SemanticVersion(int[] numbers, string[] labels)
    {
        _numbers = numbers;
        _labels = labels;
    }

    public bool IsPrerelease => _labels.Length > 0;

    /// <summary>The MAJOR.MINOR that a version shares with its fixes.</summary>
    public string Line => $"{_numbers[0]}.{_numbers[1]}";

    [GeneratedRegex(@"^([0-9]+)\.([0-9]+)\.([0-9]+)(?:-((?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)(?:\.(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*))*))?\z")]
    private static partial Regex Format { get; }

    public static bool TryParse(string text, [NotNullWhen(true)] out SemanticVersion? version)
    {
        version = null;
        var match = Format.Match(text);
        if (!match.Success)
        {
            return false;
        }

        var numbers = new int[3];
        for (var i = 0; i < numbers.Length; i++)
        {
            if (!int.TryParse(match.Groups[i + 1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
            {
                return false;
            }
        }

        version = new(numbers, match.Groups[4].Success ? match.Groups[4].Value.Split('.') : []);
        return true;
    }

    public static SemanticVersion Parse(string text)
    {
        return TryParse(text, out var version) ? version : throw new CheckFailedException($"'{text}' is not a version.");
    }

    public int CompareTo(SemanticVersion? other)
    {
        if (other is null)
        {
            return 1;
        }

        var order = _numbers.AsSpan().SequenceCompareTo(other._numbers);
        if (order != 0 || (!IsPrerelease && !other.IsPrerelease))
        {
            return order;
        }

        // A release follows its own prereleases.
        if (!IsPrerelease || !other.IsPrerelease)
        {
            return IsPrerelease ? -1 : 1;
        }

        foreach (var (left, right) in _labels.Zip(other._labels))
        {
            order = CompareLabels(left, right);
            if (order != 0)
            {
                return order;
            }
        }

        return _labels.Length.CompareTo(other._labels.Length);
    }

    public override string ToString()
    {
        var numbers = string.Join('.', _numbers);
        return IsPrerelease ? $"{numbers}-{string.Join('.', _labels)}" : numbers;
    }

    private static int CompareLabels(string left, string right)
    {
        var isLeftNumber = left.All(char.IsAsciiDigit);
        var isRightNumber = right.All(char.IsAsciiDigit);
        if (isLeftNumber != isRightNumber)
        {
            // A number precedes a word.
            return isLeftNumber ? -1 : 1;
        }

        // With no leading zeros, the longer of two numbers is the larger one.
        return isLeftNumber && left.Length != right.Length
            ? left.Length.CompareTo(right.Length)
            : string.CompareOrdinal(left, right);
    }
}
