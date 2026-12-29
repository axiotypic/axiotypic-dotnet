// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>
/// One curve for each sample, which shows how the sample's ranks among all the values build up, compared with a
/// <see cref="RankBand"/>.
/// </summary>
/// <remarks>
/// For example, a curve at 0.7 when the horizontal coordinate is 0.5 means that 70% of that sample lies in the
/// lower half of the pooled ranks. The sample is overrepresented among the smaller values.
/// </remarks>
public sealed class RankCurves
{
    private readonly double[] _heights;
    private readonly bool[] _isInside;

    internal RankCurves(RankBand band, double[] heights, bool[] isInside)
    {
        Band = band;
        _heights = heights;
        _isInside = isInside;
    }

    /// <summary>Gets the band that the curves were compared with.</summary>
    public RankBand Band { get; }

    /// <summary>Gets whether every curve is inside or touches the band at every point tested.</summary>
    public bool AreInside => !_isInside.AsSpan().Contains(false);

    /// <summary>
    /// Gets the curve of a sample. At each of <see cref="RankBand.Points"/>, it is the share of the sample's values that
    /// are among that share of all the values, counted from the smallest.
    /// </summary>
    /// <param name="sample">The zero-based sample.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such sample.</exception>
    public ReadOnlySpan<double> GetCurve(int sample)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)sample, (uint)_isInside.Length, nameof(sample));
        var count = Band.Points.Length;
        return _heights.AsSpan(sample * count, count);
    }

    /// <summary>Gets whether the curve of one sample stays inside the band.</summary>
    /// <param name="sample">The zero-based sample.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no such sample.</exception>
    public bool IsInside(int sample)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)sample, (uint)_isInside.Length, nameof(sample));
        return _isInside[sample];
    }
}
