// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Conditioning;
using Axiotypic.Statistics.Forecasting.StateSpace;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>The variances of the changes in each part of a series and of its measurement errors.</summary>
internal readonly record struct StructuralVariances(double Level, double Slope, double Season, double Measurement)
{
    internal double Largest => Math.Max(Math.Max(Level, Slope), Math.Max(Season, Measurement));

    internal StructuralVariances Scale(int exponent)
    {
        return new(ChangeUnit(Level), ChangeUnit(Slope), ChangeUnit(Season), ChangeUnit(Measurement));

        // A power of two changes no digits unless a smaller variance runs out of range.
        double ChangeUnit(double variance)
        {
            var scaled = Math.ScaleB(variance, exponent);
            return Math.ScaleB(scaled, -exponent) == variance
                ? scaled
                : throw new ArithmeticException("The variances differ too much to express in the same units.");
        }
    }
}

/// <summary>A changing level with an optional slope and season, all with unknown starting values.</summary>
/// <remarks>
/// <para>
/// The state holds the level, the slope if there is one, and for a season one effect for each part, with the current
/// part first, and then the last change of the season. Each period the oldest effect returns to the front, less the last
/// change and plus a new one. The effects then always add up to the last change.
/// </para>
/// <para>
/// This is the usual model, in which an effect is minus the sum of the others plus a change. That sum is a poor way to
/// calculate it here. For a season that never changes, some unseen effects have exactly zero variance in the finite
/// part of the state. A rounded sum can make that variance negative.
/// </para>
/// </remarks>
internal sealed class StructuralForecaster : Forecaster
{
    private readonly bool _hasSlope;
    private readonly double _damping;
    private readonly int _season;
    private readonly StructuralVariances _variances;

    internal StructuralForecaster(Trend trend, int season, StructuralVariances variances, double damping)
        : base(GetName(trend, season))
    {
        _hasSlope = trend != Trend.None;
        _damping = damping;
        _season = season;
        _variances = variances;
    }

    private static string GetName(Trend trend, int season)
    {
        var slope = trend == Trend.Damped ? "damped trend" : "trend";
        return (trend, season) switch
        {
            (Trend.None, _) => $"Level and season ({season})",
            (_, 1) => $"Level and {slope}",
            _ => $"Level, {slope} and season ({season})",
        };
    }

    private int FirstEffect => _hasSlope ? 2 : 1;

    private int StateLength => GetStateLength(_hasSlope, _season);

    private static int GetStateLength(bool hasSlope, int season) =>
        checked((hasSlope ? 2 : 1) + (season > 1 ? season + 1 : 0));

    protected override ForecastModel FitCore(ReadOnlySpan<double> history) => Filter(history);

    internal StructuralModel Filter(ReadOnlySpan<double> history)
    {
        var first = CheckHistory(history, _hasSlope, _season);

        // Measure from the first reading, in a unit near the largest standard deviation.
        var units = new LocalLevelUnits(history[first], _variances.Largest == 0 ? 0 : Math.ILogB(_variances.Largest) >> 1);
        var variances = _variances.Scale(-2 * units.Exponent);
        var n = StateLength;
        var matrix = CreateTransition();
        var transition = new StateTransition(new ReadOnlyTensorSpan<double>(matrix, [n, n]), new double[n],
            new ReadOnlyTensorSpan<double>(CreateChanges(variances), [n, n]));
        var design = new double[n];
        design[0] = 1;
        if (_season > 1)
        {
            design[FirstEffect] = 1;
        }

        var measurement = new StateMeasurement(new ReadOnlyTensorSpan<double>(design, [1, n]), [0],
            new ReadOnlyTensorSpan<double>([variances.Measurement], [1, 1]));

        // A completely unknown state stays so over a gap, so the rows before the first reading say nothing.
        var state = FilterState.Create(new double[n], new ReadOnlyTensorSpan<double>(new double[n * n], [n, n]));
        var start = new UnknownStart(matrix, design, CreateBasis());
        var seen = new bool[_season];
        var needsRepeat = _hasSlope;
        var updates = 0;
        for (var row = first; row < history.Length; row++)
        {
            if (row > first)
            {
                state = Check(state.Predict(transition), row);
                start.Predict();
            }

            if (double.IsNaN(history[row]))
            {
                continue;
            }

            var reading = units.Center(history[row], 1);
            if (!double.IsFinite(reading))
            {
                throw new OverflowException($"The value at row {row} is too far from the first one for these variances.");
            }

            // The first reading of each part of the season finds its effect together with the level. The first one that
            // repeats a part finds the slope. Any other depends only on what is known.
            var part = row % _season;
            var repeats = seen[part];
            seen[part] = true;
            if (!repeats || needsRepeat)
            {
                needsRepeat &= !repeats;
                state = Check(start.Observe(state, reading, variances.Measurement, row), row);
            }
            else
            {
                state = Check(state.Observe(measurement, [reading]), row);
                updates++;
            }
        }

        // A density per unit of the reading. The readings that found an unknown have none, whatever the unit.
        var logLikelihood = start.LogLikelihood + (state.LogLikelihood - updates * (units.Exponent * Math.Log(2)));
        return new StructuralModel(state, logLikelihood, units, variances, _hasSlope, _damping, _season);
    }

    /// <summary>
    /// Finds the first reading, after checking that the readings settle every starting value and leave some to spare.
    /// </summary>
    internal static int CheckHistory(ReadOnlySpan<double> history, bool hasSlope, int season, int spare = 0)
    {
        var first = -1;
        var known = 0;
        for (var row = 0; row < history.Length; row++)
        {
            if (!double.IsNaN(history[row]))
            {
                first = first < 0 ? row : first;
                known++;
            }
        }

        // Look for the parts only if there can be enough, so that a huge season allocates nothing.
        var needed = (long)season + (hasSlope ? 1 : 0) + spare;
        var missing = 0;
        if (known >= season)
        {
            // Every state needs a square covariance, even if the history has only one season.
            var length = GetStateLength(hasSlope, season);
            if ((long)length * length > Array.MaxLength)
            {
                throw new OverflowException($"The state covariance for a season of {season} is too large for an array.");
            }

            var seen = new bool[season];
            for (var row = first; row < history.Length; row++)
            {
                seen[row % season] |= !double.IsNaN(history[row]);
            }

            missing = seen.AsSpan().Count(false);
        }

        if (known >= needed && missing == 0)
        {
            return first;
        }

        var message = season == 1
            ? $"A trend needs at least {needed} known values, and the history has {known}."
            : $"A season of {season}{(hasSlope ? " with a trend" : "")} needs at least {needed} known values, one in each "
                + $"part of the season{(hasSlope ? " and a second in at least one part" : "")}. The history has {known}"
                + (missing == 0 ? "." : $", and {missing} of the parts {(missing == 1 ? "has" : "have")} none.");
        throw new ArgumentException(message, nameof(history));
    }

    private double[] CreateTransition()
    {
        var n = StateLength;
        var matrix = new double[n * n];
        matrix[0] = 1;
        if (_hasSlope)
        {
            matrix[1] = 1;
            matrix[n + 1] = _damping;
        }

        if (_season > 1)
        {
            var effect = FirstEffect;
            matrix[effect * n + n - 2] = 1;
            matrix[effect * n + n - 1] = -1;
            for (var i = effect + 1; i < n - 1; i++)
            {
                matrix[i * n + i - 1] = 1;
            }
        }

        return matrix;
    }

    private double[] CreateChanges(StructuralVariances variances)
    {
        var n = StateLength;
        var covariance = new double[n * n];
        covariance[0] = variances.Level;
        if (_hasSlope)
        {
            covariance[n + 1] = variances.Slope;
        }

        if (_season > 1)
        {
            // The new effect and the last change share one error.
            var effect = FirstEffect;
            covariance[effect * n + effect] = covariance[effect * n + n - 1] = variances.Season;
            covariance[(n - 1) * n + effect] = covariance[^1] = variances.Season;
        }

        return covariance;
    }

    // One column for the level, the slope and each effect but the oldest, which is minus the sum of the others.
    private List<double[]> CreateBasis()
    {
        var n = StateLength;
        var basis = new List<double[]>();
        for (var i = 0; i < (_season > 1 ? n - 2 : n); i++)
        {
            var column = new double[n];
            column[i] = 1;
            if (i >= FirstEffect)
            {
                column[n - 2] = -1;
            }

            basis.Add(column);
        }

        return basis;
    }

    private static T Check<T>(T state, int row)
        where T : FilterState => state.Status switch
        {
            GaussianConditioningStatus.Success => state,
            GaussianConditioningStatus.SingularInnovation => throw new InvalidOperationException(
                $"The observation at row {row} has zero predictive variance."),
            var status => throw new ArithmeticException($"The filter failed at row {row} ({status})."),
        };
}
