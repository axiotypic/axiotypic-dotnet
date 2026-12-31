// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>A forecast made of whole simulated futures, each with one value for every period.</summary>
/// <remarks>
/// Ask a question about a year of each path and then count or average the answers. That allows for errors that carry over
/// from month to month. Each point in <see cref="Forecast.Periods"/> and <see cref="Forecast.Total"/> is a mean over the
/// paths. Each range runs between two quantiles of the paths, interpolated as in <see cref="QuantileMethod.Linear"/>.
/// A range cannot reach past the most extreme path, so a level close to 1 needs many paths.
/// </remarks>
public sealed class SimulatedForecast : Forecast
{
    private readonly double[] _values;

    private SimulatedForecast(double[] values, double[] totals, ForecastValue[] periods)
        : base(new PathValue(totals, 0, 1), periods)
    {
        _values = values;
        PathTotals = ImmutableCollectionsMarshal.AsImmutableArray(totals);
    }

    /// <summary>Takes ownership of the values, which hold one path after another, and of the total of each path.</summary>
    internal static SimulatedForecast Create(double[] values, double[] totals)
    {
        var horizon = values.Length / totals.Length;
        var periods = new ForecastValue[horizon];
        for (var i = 0; i < horizon; i++)
        {
            periods[i] = new PathValue(values, i, horizon);
        }

        return new SimulatedForecast(values, totals, periods);
    }

    /// <summary>Gets the number of simulated futures.</summary>
    public int PathCount => PathTotals.Count;

    /// <summary>Gets the total of each path. Their order is that of <see cref="GetPath"/>.</summary>
    public IReadOnlyList<double> PathTotals { get; }

    /// <summary>Gets one simulated future. The first value is one period ahead.</summary>
    /// <param name="path">The zero-based number of the path.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="path"/> is negative, or not less than
    /// <see cref="PathCount"/>.</exception>
    public ReadOnlySpan<double> GetPath(int path)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(path);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(path, PathCount);

        return _values.AsSpan(path * Horizon, Horizon);
    }

    /// <summary>The values at one position of every path.</summary>
    private sealed class PathValue(double[] values, int start, int step) : ForecastValue(Mean(values, start, step))
    {
        protected override (double Lower, double Upper) GetIntervalCore(double level)
        {
            // Totals are contiguous. For a single period, the same position in the next path is one horizon away.
            var count = values.Length / step;
            var sample = new ReadOnlyTensorSpan<double>(values.AsSpan(start), [count], [count == 1 ? 0 : step]);
            var tail = 0.5 * (1.0 - level);
            Span<double> ends = stackalloc double[2];
            Stats.Quantiles(sample, [tail, 1.0 - tail], ends);
            return (ends[0], ends[1]);
        }

        // The sum of the paths can be too large for a double where the mean is not.
        private static double Mean(double[] values, int start, int step)
        {
            var sum = new ExactProductSum();
            // Counting paths keeps the final increment in range even when values.Length is near int.MaxValue.
            var count = values.Length / step;
            for (var i = 0; i < count; i++)
            {
                sum.AddProduct(values[start + i * step], 1);
            }

            return sum.GetSum(count);
        }
    }
}
