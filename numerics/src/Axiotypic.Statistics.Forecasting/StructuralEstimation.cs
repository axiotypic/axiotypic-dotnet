// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>The setting that makes the history most likely, and the exact filter there.</summary>
/// <param name="Setting">The setting.</param>
/// <param name="Variances">Its variances in the units of the history.</param>
/// <param name="Model">The model with these variances.</param>
/// <param name="SlopeAtLimit">Whether the slope is at the upper end of its range.</param>
/// <param name="SeasonAtLimit">Whether the season is at the upper end of its range.</param>
internal sealed record StructuralEstimate(StructuralSetting Setting, StructuralVariances Variances, StructuralModel Model,
    bool SlopeAtLimit, bool SeasonAtLimit);

/// <summary>An average over the settings, whether or not it settled. The mixture has its own units.</summary>
internal sealed class StructuralWeightedFit(StructuralRound[] rounds, StructuralRound average,
    StructuralMixture posterior, bool isStable)
{
    // The top tenth of a range has a tenth of the starting weight.
    private const double LargestShareNearLimit = 0.25;

    /// <summary>Gets the average of each round on its own, in the units of the history.</summary>
    internal ReadOnlySpan<StructuralRound> Rounds => rounds;

    /// <summary>Gets the average over the settings of every round, in the units of the history.</summary>
    internal StructuralRound Average => average;
    internal StructuralMixture Posterior => posterior;

    /// <summary>Gets whether two doublings in a row agreed. If not, every forecast must say so.</summary>
    internal bool IsStable => isStable;

    /// <summary>
    /// Gets whether the history favors slopes near the upper end of their range, so that the forecast can be too narrow.
    /// </summary>
    /// <remarks>A short history often says too little to show this.</remarks>
    internal bool SlopeMayExceedRange => average.SlopeNearLimit > LargestShareNearLimit;

    /// <summary>Gets the same for the changes of the season.</summary>
    internal bool SeasonMayExceedRange => average.SeasonNearLimit > LargestShareNearLimit;
}

/// <summary>Finds the best setting of a level with a trend or a season, and averages over all of them.</summary>
internal sealed class StructuralEstimation
{
    private const int FirstCount = 256;

    // The search starts from this many of the best pilot points, because the likelihood can have several maxima.
    private const int StartCount = 8;

    private readonly double[] _history;
    private readonly StructuralSettingRange _range;
    private readonly LocalLevelUnits _units;
    private readonly StructuralRegression _regression;
    private readonly List<(double[] Point, double LogWeight)> _pilot = [];
    private readonly StructuralProposal _proposal;

    /// <summary>Checks the history and weighs the pilot settings.</summary>
    internal StructuralEstimation(ReadOnlySpan<double> history, Trend trend, int season)
    {
        if (trend == Trend.None && season == 1)
        {
            throw new ArgumentException("The level alone has its own calculation.", nameof(trend));
        }

        // Three spare readings give the variance of the scale a finite mean, as for the level.
        var first = StructuralForecaster.CheckHistory(history, trend != Trend.None, season, spare: 3);
        _history = history.ToArray();
        _range = new StructuralSettingRange(trend, season);

        var lowest = double.PositiveInfinity;
        var highest = double.NegativeInfinity;
        foreach (var value in history)
        {
            // The smaller of a number and NaN is NaN.
            lowest = double.IsNaN(value) ? lowest : Math.Min(lowest, value);
            highest = double.IsNaN(value) ? highest : Math.Max(highest, value);
        }

        var spread = highest - lowest;
        _units = new LocalLevelUnits(lowest, spread == 0 ? 0 : double.IsFinite(spread) ? Math.ILogB(spread) : 1024);
        var values = new double[history.Length - first];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = _units.Center(history[first + i], 1);
        }

        _regression = new StructuralRegression(values, trend != Trend.None, season);

        // The readings are at most two here. Rounding alone leaves squares near 1e-31 for each.
        if (!(_regression.Evaluate(_range.At(new double[_range.Dimensions])).Squares > 1e-26 * values.Length))
        {
            throw new InvalidOperationException(
                "The history follows its trend and season exactly, so it does not show how large the errors are.");
        }

        _proposal = new StructuralProposal(_range.Dimensions, point =>
        {
            var weight = GetLogWeight(point);
            _pilot.Add((point, weight));
            return weight;
        });
    }

    private double GetLogWeight(ReadOnlySpan<double> point) =>
        _regression.Evaluate(_range.At(point)).GetLogWeight(_regression.DegreesOfFreedom);

    /// <summary>Doubles the settings until the range of the year settles twice in a row.</summary>
    /// <param name="maxSettings">The most settings in one round.</param>
    /// <remarks>
    /// The rule is strict. In 120 simulated series of 24 to 200 months, 7 did not settle within 4,096 settings, and doubling
    /// them again did not help. Most had single settings of slightly too much weight in a corner of the ranges. For these 7,
    /// both ends of the 90% range for the year were still within 0.33% of its width of a separate calculation. The last round
    /// alone was within 0.49%.
    /// </remarks>
    internal StructuralWeightedFit Average(int maxSettings = 4096)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSettings, FirstCount);
        var rounds = new List<StructuralRound>();
        List<StructuralSetting> allSettings = [];
        List<StructuralEvidence> allEvidence = [];
        List<double> allWeights = [];
        StructuralRound? previous = null;
        var settled = 0;
        for (var count = FirstCount; count <= maxSettings && settled < 2; count *= 2)
        {
            var settings = new StructuralSetting[count];
            var evidence = new StructuralEvidence[count];
            var weights = new double[count];
            var points = new double[count][];
            for (var i = 0; i < count; i++)
            {
                (points[i], var logDensity) = _proposal.At(i, count);
                settings[i] = _range.At(points[i]);
                evidence[i] = _regression.Evaluate(settings[i]);
                weights[i] = evidence[i].GetLogWeight(_regression.DegreesOfFreedom) - logDensity;
            }

            _proposal.Place(points, weights);
            allSettings.AddRange(settings);
            allEvidence.AddRange(evidence);
            allWeights.AddRange(weights);
            var current = new StructuralMixture(settings, evidence, weights, _regression.DegreesOfFreedom).Summary;
            settled = previous is not null && current.Passes(previous) ? settled + 1 : 0;
            previous = current;
            rounds.Add(Restore(current));
        }

        // Each round checks the ones before it with settings of its own. Each weight allows for the proposal of its own round,
        // so together they give a better average than the last alone, and more so if the rounds do not agree.
        var mixture = new StructuralMixture([.. allSettings], [.. allEvidence], [.. allWeights],
            _regression.DegreesOfFreedom);
        return new StructuralWeightedFit([.. rounds], Restore(mixture.Summary), mixture, settled == 2);
    }

    private StructuralRound Restore(StructuralRound round) => round with
    {
        Month = Restore(round.Month, 1),
        Year = Restore(round.Year, StructuralRegression.YearLength),
    };

    private LevelInterval Restore(LevelInterval interval, int periods) => new(_units.Restore(interval.Mean, periods),
        _units.Restore(interval.Lower, periods), _units.Restore(interval.Upper, periods));

    /// <summary>Searches the whole range for the most likely setting.</summary>
    internal StructuralEstimate FindBest()
    {
        var dimensions = _range.Dimensions;
        var lower = new double[dimensions];
        var upper = Enumerable.Repeat(1.0, dimensions).ToArray();
        var best = lower;
        var highest = double.NegativeInfinity;
        foreach (var (start, _) in _pilot.OrderByDescending(p => p.LogWeight).Take(StartCount))
        {
            var result = LbfgsB.Minimize(Differentiate, start, lower, upper);
            var weight = GetLogWeight(result.Point.Span);
            if (weight > highest)
            {
                highest = weight;
                best = result.Point.ToArray();
            }
        }

        // A variance is the square of its coordinate, so the slope of the likelihood is zero at zero and the search can stop
        // just short of it. Take the end itself if it is as good.
        for (var axis = 0; axis < dimensions; axis++)
        {
            foreach (var end in new[] { 0.0, 1.0 })
            {
                var moved = (double[])best.Clone();
                moved[axis] = end;
                var weight = GetLogWeight(moved);
                if (weight >= highest)
                {
                    (best, highest) = (moved, weight);
                }
            }
        }

        var setting = _range.At(best);
        var scale = _regression.Evaluate(setting).Squares / _regression.DegreesOfFreedom;
        var unit = setting.GetVariances(scale);
        var variances = new StructuralVariances(_units.RestoreVariance(unit.Level), _units.RestoreVariance(unit.Slope),
            _units.RestoreVariance(unit.Season), _units.RestoreVariance(unit.Measurement));
        var model = new StructuralForecaster(_range.Trend, _range.Season, variances, setting.Damping).Filter(_history);
        return new StructuralEstimate(setting, variances, model,
            _range.Trend != Trend.None && setting.Slope >= StructuralSettingRange.LargestSlope,
            _range.Season > 1 && setting.Season >= StructuralSettingRange.LargestSeason);

        double Differentiate(ReadOnlySpan<double> point, Span<double> gradient)
        {
            // Central differences, or one-sided ones of the same order at an end. The error is far below what the search needs.
            const double Step = 1e-4;
            var moved = point.ToArray();
            var value = GetLogWeight(moved);
            for (var axis = 0; axis < moved.Length; axis++)
            {
                var center = moved[axis];
                var side = center < Step ? 1 : center > 1 - Step ? -1 : 0;
                if (side == 0)
                {
                    gradient[axis] = -(At(center + Step) - At(center - Step)) / (2 * Step);
                }
                else
                {
                    gradient[axis] = -side * (4 * At(center + side * Step) - At(center + 2 * side * Step) - 3 * value) / (2 * Step);
                }

                moved[axis] = center;

                double At(double coordinate)
                {
                    moved[axis] = coordinate;
                    return GetLogWeight(moved);
                }
            }

            return -value;
        }
    }
}
