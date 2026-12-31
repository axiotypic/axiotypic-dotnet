// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Statistics.Regression;

/// <summary>The doses that agree with the data at a chosen confidence level.</summary>
/// <remarks>
/// Such a set is not always an interval. <see cref="InverseResponse.Fieller"/> can give two separate ranges, a range
/// without a limit on one side, every dose or none. Check <see cref="Kind"/> before you report <see cref="Ranges"/> as
/// an interval.
/// </remarks>
public sealed class ConfidenceSet
{
    private readonly DoseTransform _transform;

    // Each range is given on both scales, in the order of the transformed doses.
    private ConfidenceSet(DoseTransform transform, ConfidenceSetKind kind,
        params ReadOnlySpan<(DoseRange Transformed, DoseRange Dose)> ranges)
    {
        _transform = transform;
        Kind = kind;
        var transformed = ImmutableArray.CreateBuilder<DoseRange>(ranges.Length);
        var doses = ImmutableArray.CreateBuilder<DoseRange>(ranges.Length);
        foreach (var range in ranges)
        {
            transformed.Add(range.Transformed);
            doses.Insert(transform.IsIncreasing ? doses.Count : 0, range.Dose);
        }

        (TransformedRanges, Ranges) = (transformed.ToImmutable(), doses.ToImmutable());
    }

    /// <summary>Gets the shape of the set.</summary>
    public ConfidenceSetKind Kind { get; }

    /// <summary>Gets the ranges of doses, with the lowest first. There are at most two.</summary>
    /// <remarks>
    /// A limit belongs to the set unless it is an end of the possible doses, such as 0 or infinity for
    /// <see cref="DoseTransform.Log"/>. A dose that is too large for a double is infinity, and one that is too small is
    /// zero.
    /// </remarks>
    public IReadOnlyList<DoseRange> Ranges { get; }

    /// <summary>Gets the same ranges on the scale of the transformed doses, with the lowest first.</summary>
    public IReadOnlyList<DoseRange> TransformedRanges { get; }

    /// <summary>Returns the ranges of doses, or the kind of a set without any.</summary>
    public override string ToString() => Ranges.Count == 0 ? Kind.ToString() : string.Join(" or ", Ranges.Select(Describe));

    internal static ConfidenceSet Unidentified(DoseTransform transform) => new(transform, ConfidenceSetKind.Unidentified);

    /// <summary>Creates a set from ranges of transformed doses in order, without the parts that no dose has.</summary>
    internal static ConfidenceSet FromTransformed(DoseTransform transform, params ReadOnlySpan<DoseRange> ranges)
    {
        var (lowest, highest) = transform.TransformedRange;
        var kept = new List<(DoseRange, DoseRange)>(ranges.Length);
        var reached = 0;
        foreach (var range in ranges)
        {
            var (lower, upper) = (Math.Max(range.Lower, lowest), Math.Min(range.Upper, highest));

            // Infinity is not a transformed dose, so a range that starts or ends with it alone is empty.
            if (lower > upper || lower == double.PositiveInfinity || upper == double.NegativeInfinity)
            {
                continue;
            }

            reached += (lower == lowest ? 1 : 0) + (upper == highest ? 1 : 0);
            kept.Add((new(lower, upper), transform.GetDoses(lower, upper)));
        }

        return new(transform, GetKind(kept.Count, reached), [.. kept]);
    }

    /// <summary>Creates a set from one range of doses, without the part outside the possible doses.</summary>
    internal static ConfidenceSet FromDoses(DoseTransform transform, double lower, double upper)
    {
        var doses = new DoseRange(Math.Max(lower, transform.LowestDose), Math.Min(upper, transform.HighestDose));
        var (first, last) = (transform.TransformEnd(doses.Lower), transform.TransformEnd(doses.Upper));
        var reached = (doses.Lower == transform.LowestDose ? 1 : 0) + (doses.Upper == transform.HighestDose ? 1 : 0);
        return new(transform, GetKind(1, reached), (new(Math.Min(first, last), Math.Max(first, last)), doses));
    }

    private string Describe(DoseRange range)
    {
        var (start, end) = (range.Lower == _transform.LowestDose ? '(' : '[', range.Upper == _transform.HighestDose ? ')' : ']');
        return string.Create(CultureInfo.InvariantCulture, $"{start}{range.Lower:G6}, {range.Upper:G6}{end}");
    }

    private static ConfidenceSetKind GetKind(int ranges, int reached) => (ranges, reached) switch
    {
        (0, _) => ConfidenceSetKind.Empty,
        (1, 0) => ConfidenceSetKind.Interval,
        (1, 1) => ConfidenceSetKind.HalfLine,
        (1, _) => ConfidenceSetKind.All,
        _ => ConfidenceSetKind.TwoHalfLines,
    };
}
