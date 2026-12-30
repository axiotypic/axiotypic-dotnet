// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>The setting that makes the history most likely, and the exact filter there.</summary>
/// <param name="Setting">The setting.</param>
/// <param name="Variances">Its variances in the units of the history.</param>
/// <param name="Model">The model with these variances.</param>
internal sealed record StructuralEstimate(StructuralShares Setting, StructuralVariances Variances, StructuralModel Model)
{
    /// <summary>Gets whether the slope or the season is at the upper end of its range.</summary>
    internal ForecastWarnings Warnings => Model.Warnings;
}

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

    // The steps of the numerical derivatives, as shares of a range, and the gain in log likelihood that no longer matters.
    private const double FirstStep = 1e-4;
    private const double LastStep = 1e-8;
    private const double SearchTolerance = 1e-7;
    private const int AttemptCount = 20;

    private readonly double[] _history;
    private readonly StructuralSettingRange _range;
    private readonly LocalLevelUnits _units;
    private readonly StructuralRegression _regression;
    private readonly List<(double[] Point, double LogWeight)> _pilot = [];
    private readonly StructuralProposal _proposal;
    private readonly double[] _still;

    internal StructuralRegression Regression => _regression;
    internal LocalLevelUnits Units => _units;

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
    /// <remarks>The peak can be far narrower than the space between pilot points, so the search also starts here.</remarks>
    private double[] FindStillPoint()
    {
        var point = new double[_range.Dimensions];
        if (_range.Trend != Trend.Damped)
        {
            return point;
        }

        const int Steps = 64;
        var best = 0;
        var least = double.PositiveInfinity;
        for (var step = 0; step <= Steps; step++)
        {
            var squares = GetSquares((double)step / Steps);
            (best, least) = squares < least ? (step, squares) : (best, least);
        }

        // An exact fit leaves zero, so the search can follow the squares down to the last digits of the damping.
        var options = new ScalarSolverOptions { AbsoluteTolerance = 1e-16, RelativeTolerance = 1e-16 };
        var result = ScalarMinimization.Brent(GetSquares, (double)Math.Max(0, best - 1) / Steps,
            (double)Math.Min(Steps, best + 1) / Steps, options);
        point[^1] = result.Value < least ? result.X : (double)best / Steps;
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
    /// weights. In 120 simulated series of 24 to 200 months, 10 did not settle within 4,096 settings.
    /// For these 10, both ends of the 90% range for the year were still within 0.32% of its width of a separate calculation.
    /// The last round alone was within 0.48%.
    /// </remarks>
    internal StructuralWeightedFit Average(int maxSettings = 4096)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSettings, FirstCount);
        var rounds = new List<StructuralRound>();
        List<StructuralShares> allSettings = [];
        List<StructuralEvidence> allEvidence = [];
        List<double> allWeights = [];
        StructuralRound? previous = null;
        var settled = 0;
        // Work on a proposal of its own, so that a second call repeats this one.
        var proposal = _proposal;
        for (var count = FirstCount; count <= maxSettings; count *= 2)
        {
            var settings = new StructuralShares[count];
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
                var combined = Combine();
                if (combined.Summary.HasEvenWeights)
                {
                    return new StructuralWeightedFit([.. rounds], Restore(combined.Summary), combined, isStable: true);
                }
            }
        }

        var last = Combine();
        return new StructuralWeightedFit([.. rounds], Restore(last.Summary), last, isStable: false);

        // Each round checks the ones before it with settings of its own. Each weight allows for the proposal of its own round,
        // so together they give a better average than the last alone, and more so if the rounds do not agree.
        StructuralMixture Combine() => new([.. allSettings], [.. allEvidence], [.. allWeights],
            _regression.DegreesOfFreedom);
    }

    private StructuralRound Restore(StructuralRound round) => round with
    {
        Month = Restore(round.Month, 1),
        Year = Restore(round.Year, StructuralRegression.YearLength),
        Variances = Restore(round.Variances),
    };

    private StructuralVariances Restore(StructuralVariances unit) => new(_units.RestoreVariance(unit.Level),
        _units.RestoreVariance(unit.Slope), _units.RestoreVariance(unit.Season), _units.RestoreVariance(unit.Measurement));

    private LevelInterval Restore(LevelInterval interval, int periods) => new(_units.Restore(interval.Mean, periods),
        _units.Restore(interval.Lower, periods), _units.Restore(interval.Upper, periods));

    /// <summary>Searches the whole range for the most likely setting.</summary>
    /// <exception cref="InvalidOperationException">The search did not settle on a best setting.</exception>
    internal StructuralEstimate FindBest()
    {
        var starts = _pilot.OrderByDescending(p => p.LogWeight).Take(StartCount).Select(p => p.Point).Prepend(_still);
        var best = _still;
        var highest = double.NegativeInfinity;
        foreach (var start in starts)
        {
            var (point, weight) = Climb(start, FirstStep);
            if (weight > highest)
            {
                (best, highest) = (point, weight);
            }
        }

        // The status of the solver is not enough. A peak can be narrower than the steps of its differences, and it can then stop
        // on the side of one. Accept a point only if neither the solver nor a move along an axis finds a better one at any size
        // of step.
        for (var attempt = 0; attempt < AttemptCount; attempt++)
        {
            var before = highest;
            for (var step = FirstStep; step > 0.5 * LastStep; step /= 100)
            {
                var (point, weight) = Climb(best, step);
                (best, highest) = weight > highest ? (point, weight) : (best, highest);
            }

            (best, highest) = MoveAlongAxes(best, highest);
            if (highest - before <= SearchTolerance)
            {
                return CreateEstimate(best);
            }
        }

        throw new InvalidOperationException("The search for the most likely setting did not settle.");
    }

    private (double[] Point, double LogWeight) Climb(double[] start, double step)
    {
        var lower = new double[start.Length];
        var upper = Enumerable.Repeat(1.0, start.Length).ToArray();
        var result = LbfgsB.Minimize((point, gradient) => Differentiate(point, gradient, step), start, lower, upper,
            new LbfgsOptions { MaxEvaluations = 200 });
        return (result.Point.ToArray(), GetLogWeight(result.Point.Span));
    }

    // This also reaches an end exactly. A variance is the square of its coordinate, so the slope of the likelihood is zero at zero
    // and the solver can stop just short of it.
    private (double[] Point, double LogWeight) MoveAlongAxes(double[] best, double highest)
    {
        for (var axis = 0; axis < best.Length; axis++)
        {
            var center = best[axis];
            List<double> places = [0, 1];
            for (var size = 0.1; size > 0.5 * LastStep; size /= 10)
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
        var variances = Restore(setting.GetVariances(scale));
        var model = new StructuralForecaster(_range.Trend, _range.Season, variances, setting.Damping).Filter(_history);
        model.Warnings = (setting.Slope >= StructuralSettingRange.LargestSlope ? ForecastWarnings.SlopeNearLimit : 0)
            | (setting.Season >= StructuralSettingRange.LargestSeason ? ForecastWarnings.SeasonNearLimit : 0);
        return new StructuralEstimate(setting, variances, model);
    }

    // Central differences, or one-sided ones of the same order at an end.
    private double Differentiate(ReadOnlySpan<double> point, Span<double> gradient, double step)
    {
        var moved = point.ToArray();
        var value = GetLogWeight(moved);
        for (var axis = 0; axis < moved.Length; axis++)
        {
            var center = moved[axis];
            var side = center < step ? 1 : center > 1 - step ? -1 : 0;
            gradient[axis] = side == 0
                ? -(At(center + step) - At(center - step)) / (2 * step)
                : -side * (4 * At(center + side * step) - At(center + 2 * side * step) - 3 * value) / (2 * step);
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
