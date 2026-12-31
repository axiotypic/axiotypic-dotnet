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

/// <summary>An average over the settings. Without a stable one there is no mixture. The mixture has its own units.</summary>
internal sealed class StructuralWeightedFit(StructuralRound[] rounds, StructuralRound average,
    StructuralMixture? posterior)
{
    // The top tenth of a range has a tenth of the starting weight.
    private const double LargestShareNearLimit = 0.25;

    /// <summary>Gets the average of each round on its own, in the units of the history.</summary>
    internal ReadOnlySpan<StructuralRound> Rounds => rounds;

    /// <summary>Gets the average over every round, or the last round if the average did not settle.</summary>
    internal StructuralRound Average => average;
    internal StructuralMixture? Posterior => posterior;
    internal bool IsStable => posterior is not null;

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
    private const int RidgeCount = 64;

    // The gain in log likelihood that no longer matters.
    private const double SearchTolerance = 1e-7;
    private const int AttemptCount = 20;

    private static readonly ScalarSolverOptions s_finest = new() { AbsoluteTolerance = 1e-16, RelativeTolerance = 1e-16 };

    private readonly double[] _history;
    private readonly StructuralSettingRange _range;
    private readonly LocalLevelUnits _units;
    private readonly StructuralRegression _regression;
    private readonly List<(double[] Point, double LogWeight)> _pilot = [];
    private readonly StructuralProposal _proposal;
    private readonly double[] _still;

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

        // If only the starting values explain the history, no setting has a scale. The readings are at most two here, and
        // rounding alone leaves squares near 1e-31 for each.
        _still = FindStillPoint();
        if (!(_regression.Evaluate(_range.At(_still)).Squares > 1e-26 * values.Length))
        {
            throw new InvalidOperationException(
                "The history follows its trend and season exactly, so it does not show how large the errors are.");
        }

        _proposal = StructuralProposal.Create(_range.Dimensions, point =>
        {
            var weight = GetLogWeight(point);
            _pilot.Add((point, weight));
            return weight;
        });
    }

    /// <summary>Finds the damping that leaves least to explain if nothing changes after the start.</summary>
    /// <remarks>
    /// This shows whether the history is an exact fit. The search also starts from this damping on a thin ridge.
    /// </remarks>
    private double[] FindStillPoint()
    {
        var point = new double[_range.Dimensions];
        if (_range.Trend != Trend.Damped)
        {
            return point;
        }

        // An exact fit leaves zero, so the search can follow the squares down to the last digits of the damping. It never tries the
        // ends themselves.
        var inside = ScalarMinimization.Brent(GetSquares, 0, 1, s_finest).X;
        point[^1] = new[] { 0, 1, inside }.MinBy(GetSquares);
        return point;

        double GetSquares(double damping)
        {
            point[^1] = damping;
            return _regression.Evaluate(_range.At(point)).Squares;
        }
    }

    private double GetLogWeight(ReadOnlySpan<double> point) =>
        _regression.Evaluate(_range.At(point)).GetLogWeight(_regression.DegreesOfFreedom);

    /// <summary>Doubles the settings until the range of the year settles twice in a row.</summary>
    /// <param name="maxSettings">The most settings in one round.</param>
    /// <remarks>
    /// The rule is strict. The last three rounds must agree, and the settings of all rounds together must keep the limits on the
    /// weights. All of 120 simulated series of 24 to 200 months settled within 4,096 settings. Of 54 very smooth series, with
    /// errors of 0.1% to 1% of their growth, 4 did not.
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
        // Work on a proposal of its own, so that a second call repeats this one.
        var proposal = _proposal;
        for (var count = FirstCount; count <= maxSettings; count *= 2)
        {
            var settings = new StructuralSetting[count];
            var evidence = new StructuralEvidence[count];
            var weights = new double[count];
            var points = new double[count][];
            for (var i = 0; i < count; i++)
            {
                (points[i], var logDensity) = proposal.At(i, count);
                settings[i] = _range.At(points[i]);
                evidence[i] = _regression.Evaluate(settings[i]);
                weights[i] = evidence[i].GetLogWeight(_regression.DegreesOfFreedom) - logDensity;
            }

            proposal = new StructuralProposal(_range.Dimensions, points, weights);
            allSettings.AddRange(settings);
            allEvidence.AddRange(evidence);
            allWeights.AddRange(weights);
            var current = new StructuralMixture(settings, evidence, weights, _regression.DegreesOfFreedom).Summary;
            settled = previous is not null && current.Passes(previous) ? settled + 1 : 0;
            previous = current;
            rounds.Add(Restore(current));
            if (settled >= 2)
            {
                // Each round checks the ones before it with settings of its own. Each weight allows for the
                // proposal of its own round, so together they give a better average than the last alone.
                var mixture = new StructuralMixture([.. allSettings], [.. allEvidence], [.. allWeights],
                    _regression.DegreesOfFreedom);
                if (mixture.Summary.HasEvenWeights)
                {
                    return new StructuralWeightedFit([.. rounds], Restore(mixture.Summary), mixture);
                }
            }
        }

        return new StructuralWeightedFit([.. rounds], rounds[^1], posterior: null);
    }

    private StructuralRound Restore(StructuralRound round) => round with
    {
        Month = Restore(round.Month, 1),
        Year = Restore(round.Year, StructuralRegression.YearLength),
    };

    private LevelInterval Restore(LevelInterval interval, int periods) => new(_units.Restore(interval.Mean, periods),
        _units.Restore(interval.Lower, periods), _units.Restore(interval.Upper, periods));

    /// <summary>Searches the whole range for the most likely setting.</summary>
    /// <exception cref="InvalidOperationException">The search did not settle on a best setting.</exception>
    /// <exception cref="OverflowException">A variance is too large or too small for a <see cref="double"/>, which starts with
    /// readings that spread over about 1e154 or 1e−154.</exception>
    internal StructuralEstimate FindBest()
    {
        var candidates = _pilot;
        var isRidge = IsRidge(_pilot.MaxBy(p => p.LogWeight).Point);
        if (isRidge)
        {
            // Only pilot points that happen to be near the ridge have a fair weight. Move even ones onto it instead, and enough of
            // them to have starts near each peak.
            candidates = [.. _pilot.Take(RidgeCount).Select(p =>
            {
                double[] point = [.. p.Point.AsSpan(0, _range.Dimensions - 1), _still[^1]];
                FitDamping(point);
                return (point, GetLogWeight(point));
            })];
        }

        var starts = candidates.OrderByDescending(p => p.LogWeight).Take(StartCount).Select(p => p.Point);
        var best = _still;
        var highest = double.NegativeInfinity;
        foreach (var start in starts)
        {
            var (point, weight) = Climb(start, isRidge);
            if (weight > highest)
            {
                (best, highest) = (point, weight);
            }
        }

        // The status of the solver is not enough, because it can stop on the side of a peak. Accept a point only if neither a new
        // climb from there nor a move along an axis finds a better one.
        for (var attempt = 0; attempt < AttemptCount; attempt++)
        {
            var before = highest;
            var (point, weight) = Climb(best, isRidge);
            (best, highest) = weight > highest ? (point, weight) : (best, highest);
            (best, highest) = MoveAlongAxes(best, highest);
            if (highest - before <= SearchTolerance)
            {
                return CreateEstimate(best);
            }
        }

        throw new InvalidOperationException("The search for the most likely setting did not settle.");
    }

    private (double[] Point, double LogWeight) Climb(double[] start, bool isRidge)
    {
        var point = (double[])start.Clone();
        var count = isRidge ? start.Length - 1 : start.Length;
        var result = LbfgsB.Minimize((trial, gradient) =>
        {
            trial.CopyTo(point);
            if (isRidge)
            {
                FitDamping(point);
            }

            return Differentiate(point, gradient);
        }, start.AsSpan(0, count), new double[count], [.. Enumerable.Repeat(1.0, count)], new LbfgsOptions { MaxEvaluations = 200 });
        result.Point.Span.CopyTo(point);
        if (isRidge)
        {
            FitDamping(point);
        }

        return (point, GetLogWeight(point));
    }

    // A very smooth history fixes the damping far more sharply than the rest, and the best damping changes with the rest. The peak
    // is then a thin bent ridge that a search over everything cannot follow, so the search fits the damping again at each trial.
    // This is a ridge if a hundredth of the range of the damping makes the history far less likely.
    private bool IsRidge(double[] point)
    {
        if (_range.Trend != Trend.Damped)
        {
            return false;
        }

        var fitted = (double[])point.Clone();
        FitDamping(fitted);
        var highest = GetLogWeight(fitted);
        fitted[^1] += fitted[^1] < 0.5 ? 0.01 : -0.01;
        return highest - GetLogWeight(fitted) > 10;
    }

    // The squares are smooth in the damping however narrow the peak is, so they lead to it. The likelihood then gives the top.
    private void FitDamping(double[] point)
    {
        var trial = (double[])point.Clone();
        point[^1] = Search(value => GetEvidence(value).Squares, 0.2);
        point[^1] = Search(value => -GetEvidence(value).GetLogWeight(_regression.DegreesOfFreedom), 1e-3);

        double Search(Func<double, double> function, double reach)
        {
            var center = point[^1];
            var result = ScalarMinimization.Brent(function, Math.Max(0, center - reach), Math.Min(1, center + reach), s_finest);
            return result.Value < function(center) ? result.X : center;
        }

        StructuralEvidence GetEvidence(double damping)
        {
            trial[^1] = damping;
            return _regression.Evaluate(_range.At(trial));
        }
    }

    // This also reaches an end exactly. A variance is the square of its coordinate, so the slope of the likelihood is zero at zero
    // and the solver can stop just short of it.
    private (double[] Point, double LogWeight) MoveAlongAxes(double[] best, double highest)
    {
        for (var axis = 0; axis < best.Length; axis++)
        {
            var center = best[axis];
            List<double> places = [0, 1];
            for (var size = 0.1; size > 5e-9; size /= 10)
            {
                places.Add(Math.Min(1, center + size));
                places.Add(Math.Max(0, center - size));
            }

            foreach (var place in places)
            {
                var moved = (double[])best.Clone();
                moved[axis] = place;
                var weight = GetLogWeight(moved);
                if (weight > highest || (weight == highest && place is 0 or 1))
                {
                    (best, highest) = (moved, weight);
                }
            }
        }

        return (best, highest);
    }

    private StructuralEstimate CreateEstimate(double[] best)
    {
        var setting = _range.At(best);
        var scale = _regression.Evaluate(setting).Squares / _regression.DegreesOfFreedom;
        var unit = setting.GetVariances(scale);
        var variances = new StructuralVariances(_units.RestoreVariance(unit.Level), _units.RestoreVariance(unit.Slope),
            _units.RestoreVariance(unit.Season), _units.RestoreVariance(unit.Measurement));
        var model = new StructuralForecaster(_range.Trend, _range.Season, variances, setting.Damping).Filter(_history);
        return new StructuralEstimate(setting, variances, model,
            _range.Trend != Trend.None && setting.Slope >= StructuralSettingRange.LargestSlope,
            _range.Season > 1 && setting.Season >= StructuralSettingRange.LargestSeason);
    }

    // Central differences, or one-sided ones of the same order at an end.
    private double Differentiate(ReadOnlySpan<double> point, Span<double> gradient)
    {
        const double Step = 1e-4;
        var moved = point.ToArray();
        var value = GetLogWeight(moved);
        for (var axis = 0; axis < gradient.Length; axis++)
        {
            var center = moved[axis];
            var side = center < Step ? 1 : center > 1 - Step ? -1 : 0;
            gradient[axis] = side == 0
                ? -(At(center + Step) - At(center - Step)) / (2 * Step)
                : -side * (4 * At(center + side * Step) - At(center + 2 * side * Step) - 3 * value) / (2 * Step);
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
