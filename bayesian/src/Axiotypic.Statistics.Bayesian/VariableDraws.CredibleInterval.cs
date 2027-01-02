// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class VariableDraws
{
    /// <summary>Finds the shortest contiguous 90% interval for a scalar across all chains.</summary>
    /// <remarks>Gives the same result as <see cref="ShortestInterval(double, int)"/> for element 0 and level 0.9.</remarks>
    /// <exception cref="InvalidOperationException">The variable has more than one element.</exception>
    public CredibleInterval ShortestInterval() => ShortestInterval(0.9, OnlyElement());

    /// <summary>Finds the shortest contiguous interval for a scalar across all chains.</summary>
    /// <remarks>Gives the same result as <see cref="ShortestInterval(double, int)"/> for element 0.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside (0, 1).</exception>
    /// <exception cref="InvalidOperationException">The variable has more than one element.</exception>
    public CredibleInterval ShortestInterval(double level) => ShortestInterval(level, OnlyElement());

    /// <summary>Finds the shortest contiguous interval for one element across all chains.</summary>
    /// <remarks>
    /// The interval contains at least the requested fraction <paramref name="level"/> of the sorted draws.
    /// After reweighting, use the sum of the normalized weights and ignore draws of zero weight. Endpoints are observed
    /// values without interpolation. Equal widths favor the lowest lower endpoint. All ties at either endpoint count,
    /// so <see cref="CredibleInterval.CoveredMass"/> can exceed the requested level.
    /// A single interval can span a gap between modes. A nonlinear transformation can change which window is shortest.
    /// For a central interval, use <see cref="Summary(int, double)"/>.
    /// A number on its own is the level. To leave out the level, name the element, as in
    /// <c>ShortestInterval(element: 1)</c>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The level is outside (0, 1) or the element is out of range.
    /// </exception>
    /// <example>
    /// An exponential waiting time with rate one has most of its probability near zero.
    /// Its shortest 90% interval runs from zero to ln(10), about 2.30. A central 90%
    /// interval starts near 0.05 and ends near 3.00. Finite samples approximate these limits.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Bayesian;
    ///
    /// var model = new Model();
    /// model.Parameter("wait", new Exponential(1));
    /// var wait = model.SamplePrior(20_000, 42)["wait"];
    /// var central = wait.Summary(level: 0.9);
    /// var shortest = wait.ShortestInterval(0.9);
    /// </code>
    /// <code language="fsharp">
    /// open Axiotypic.Statistics.Bayesian
    ///
    /// let model = Model()
    /// model.Parameter("wait", Exponential 1.) |&gt; ignore
    /// let wait = model.SamplePrior(20_000, 42UL).["wait"]
    /// let central = wait.Summary(level = 0.9)
    /// let shortest = wait.ShortestInterval(0.9)
    /// </code>
    /// </example>
    // A call without an element binds to an overload above, so no source uses the default element. Without the defaults,
    // ShortestInterval(element: 1) would need an overload that takes one integer, and that overload would also take a level
    // of 95 / 100, which is the integer 0.
    public CredibleInterval ShortestInterval(double level = 0.9, int element = 0)
    {
        SummaryOptions.CheckLevel(level);
        return FindShortestInterval(ToArray(element), level, null) with { Level = level, Kind = SummaryInterval.Shortest };
    }

    // Both the standalone interval and the table can sort their private draw buffers in place.
    private CredibleInterval FindShortestInterval(double[] values, double level, double[]? scratch,
        SummaryCancellation cancellation = default)
    {
        var count = values.Length;
        double[]? weights = null;
        if (_weights is not null)
        {
            // Excluded predictions can have no value. Keep only the support and sort private copies.
            weights = scratch ?? new double[count];
            count = 0;
            for (var i = 0; i < values.Length; i++)
            {
                if (_weights[i] > 0)
                {
                    values[count] = values[i];
                    weights[count++] = _weights[i];
                }
            }
        }

        cancellation.Start(SummaryPhase.SortInterval);
        Array.Sort(values, weights, 0, count);
        cancellation.Start(SummaryPhase.ScanInterval);
        return ShortestWindow(values.AsSpan(0, count), weights, level);
    }

    private static CredibleInterval ShortestWindow(ReadOnlySpan<double> values, double[]? weights, double level)
    {
        // The entire support has mass one even when the normalized weights round down.
        var best = new CredibleInterval(values[0], values[^1], 1);
        var mass = new CompensatedSum();
        var left = 0;
        for (var right = 0; right < values.Length; right++)
        {
            if (weights is not null)
            {
                mass.Add(weights[right]);
            }

            // Move each endpoint past a whole group of ties so the mass is that of the closed interval.
            if (right + 1 < values.Length && values[right + 1] == values[right])
            {
                continue;
            }

            // Once a left endpoint qualifies, extending its window can only make it wider.
            while (left <= right)
            {
                var covered = weights is null ? (double)(right - left + 1) / values.Length : Math.Min(1, mass.Value);
                if (covered < level)
                {
                    break;
                }

                var lower = values[left];
                if (IsShorter(lower, values[right], best.Lower, best.Upper))
                {
                    best = new CredibleInterval(lower, values[right], covered);
                }

                do
                {
                    if (weights is not null)
                    {
                        mass.Add(-weights[left]);
                    }

                    left++;
                }
                while (left <= right && values[left] == lower);
            }
        }

        return best;
    }

    private static bool IsShorter(double lower, double upper, double bestLower, double bestUpper)
    {
        var width = upper - lower;
        var previous = bestUpper - bestLower;
        if (width == previous && double.IsInfinity(width))
        {
            // Both differences overflow. At this scale halving all four endpoints is exact.
            return IsShorter(lower / 2, upper / 2, bestLower / 2, bestUpper / 2);
        }

        // Distinct widths can round to the same double. A true tie keeps the earlier window.
        return width != previous ? width < previous :
            FloatingPointSummation<double>.RoundingError(upper, -lower, width) <
            FloatingPointSummation<double>.RoundingError(bestUpper, -bestLower, previous);
    }
}
