// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Integration;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

namespace StudyDesigner.Core;

/// <summary>
/// The t test of a planned study. Axiotypic.Statistics plans the tests of one and two means. A regression with other variables
/// has a t test for the coefficient of the cause, and this type plans that one.
/// </summary>
internal sealed class StudyTest
{
    private const string CoefficientTest = "Test of a regression coefficient";

    private readonly PlannedTTest? _means;
    private readonly (double Spread, int Adjusted) _regression;
    private readonly AlternativeHypothesis _alternative;
    private readonly double _level;

    private StudyTest(PlannedTTest? means, double spread, int adjusted, AlternativeHypothesis alternative, double level) =>
        (_means, _regression, _alternative, _level) = (means, (spread, adjusted), alternative, level);

    /// <summary>The smallest study that the test can use.</summary>
    public int SmallestSize => _means is null ? _regression.Adjusted + 4 : 2;

    /// <summary>A test of one or two means.</summary>
    public static StudyTest ForMeans(PlannedTTest test) => new(test, 0, 0, test.Alternative, test.Level);

    /// <summary>A test of a coefficient.</summary>
    /// <param name="spread">The standard error times the square root of the size, in a large study.</param>
    /// <param name="adjusted">The number of other variables in the regression, without the intercept.</param>
    /// <param name="alternative">The direction of the test.</param>
    /// <param name="level">The significance level.</param>
    public static StudyTest ForRegression(double spread, int adjusted, AlternativeHypothesis alternative, double level) =>
        new(null, spread, adjusted, alternative, level);

    public double GetPower(int size, double effect) =>
        _means is not null ? _means.GetPower(size, effect) : GetPower(At(size), effect);

    public PlannedTTestResult GetResult(int size, double effect)
    {
        if (_means is not null)
        {
            return _means.GetResult(size, effect);
        }

        var (statistic, limit) = At(size);
        var shift = effect / _regression.Spread;
        var (above, below) = GetTails((statistic, limit), effect);
        var power = above + below;
        var estimates = (_alternative == AlternativeHypothesis.Less ? 0 : statistic.GetMeanAbove(limit, shift))
            + (_alternative == AlternativeHypothesis.Greater ? 0 : statistic.GetMeanAbove(limit, -shift));
        return new()
        {
            Test = CoefficientTest,
            Size = size,
            Effect = effect,
            StandardError = GetStandardError(size),
            DegreesOfFreedom = statistic.DegreesOfFreedom,
            Alternative = _alternative,
            Level = _level,
            Power = power,
            WrongSignRate = effect == 0 ? double.NaN : (effect > 0 ? below : above) / power,
            Exaggeration = estimates / power / double.Abs(shift),
        };
    }

    /// <summary>
    /// The distribution of the estimate divided by its planned standard error, if each estimate is scaled to the planned spread.
    /// </summary>
    /// <param name="planned">The planned study. Only its size and its standard error matter.</param>
    /// <param name="effect">The true effect.</param>
    public (Func<double, double> Density, Func<double, double> ShareAbove) GetScaledEstimates(PlannedTTestResult planned, double effect)
    {
        if (_means is null)
        {
            var coefficient = new CoefficientStatistic(planned.Size!.Value, _regression.Adjusted);
            var shift = effect / _regression.Spread;
            return (value => coefficient.GetDensity(value, shift), value => coefficient.GetShareAbove(value, shift));
        }

        var statistic = new NoncentralStudentTDistribution(planned.DegreesOfFreedom, effect / planned.StandardError);
        return (statistic.Density, statistic.UpperProbability);
    }

    public double FindEffect(int size, double target)
    {
        if (_means is not null)
        {
            return _means.FindEffect(size, target);
        }

        // Power rises with the effect, from the level at zero.
        var (test, unit) = (At(size), (_alternative == AlternativeHypothesis.Less ? -1 : 1) * GetStandardError(size));
        var upper = 1.0;
        while (GetPower(test, upper * unit) < target)
        {
            upper *= 2;
        }

        return unit * RootFinding.Brent(errors => GetPower(test, errors * unit) - target, 0, upper).X;
    }

    /// <summary>The chance that the confidence interval is no wider than this. The test is two-sided.</summary>
    /// <param name="size">The size.</param>
    /// <param name="width">The distance from one end of the interval to the other.</param>
    public double GetProbabilityOfWidth(int size, double width)
    {
        if (_means is not null)
        {
            return _means.GetProbabilityOfWidth(size, width);
        }

        // The squared width depends on two independent mean squares: what the regression leaves of the outcome, divided by what the
        // other variables leave of the cause. Their ratio has an F distribution.
        var (statistic, limit) = At(size);
        var ofCause = statistic.DegreesOfFreedom + 1;
        var ratio = width / (2 * limit * _regression.Spread);
        return new FDistribution(statistic.DegreesOfFreedom, ofCause).CumulativeProbability(ofCause * ratio * ratio);
    }

    /// <summary>Finds the smallest size that gives an interval no wider than this with the target chance.</summary>
    public PlannedSize FindSizeForWidth(double target, double width, int largestSize) =>
        Search(target, 1, largestSize, size => GetProbabilityOfWidth(size, width));

    /// <summary>The chance that there is an effect that matters and that the test finds it.</summary>
    /// <param name="size">The size.</param>
    /// <param name="effects">The plausible effects.</param>
    /// <param name="relevant">The smallest effect that matters. It is not negative.</param>
    public double GetProbabilityOfSuccess(int size, ContinuousDistribution effects, double relevant)
    {
        if (_means is not null)
        {
            return _means.GetProbabilityOfSuccess(size, effects, relevant);
        }

        var ceiling = effects.UpperProbability(relevant);
        if (ceiling == 0)
        {
            return 0;
        }

        // The power climbs from almost zero to almost one around the smallest estimate that is significant. In a large study that is
        // a tiny part of the plausible effects, so the integral has to know where it is.
        var (test, error) = (At(size), GetStandardError(size));
        double[] climb = [.. new[] { -4, 0, 4 }.Select(errors => effects.UpperProbability((test.Limit + errors) * error) / ceiling)];
        return ceiling * Integrate.GaussKronrod(share => GetPower(test, effects.UpperQuantile(share * ceiling)), 0, 1,
            new() { AbsoluteTolerance = 1e-9, RelativeTolerance = 0, Breakpoints = climb }).Value;
    }

    public PlannedSize FindSize(double target, double effect, int largestSize)
    {
        if (_means is not null)
        {
            return _means.FindSize(target, effect, largestSize);
        }

        var isReachable = _alternative switch
        {
            AlternativeHypothesis.Greater => effect > 0,
            AlternativeHypothesis.Less => effect < 0,
            _ => effect != 0,
        };
        return Search(target, isReachable ? 1 : _level, largestSize, size => GetPower(size, effect)) with { Effect = effect };
    }

    public PlannedSize FindSize(double target, ContinuousDistribution effects, int largestSize, double relevant)
    {
        if (_means is not null)
        {
            return _means.FindSize(target, effects, largestSize, relevant);
        }

        var found = Search(
            target, effects.UpperProbability(relevant), largestSize, size => GetProbabilityOfSuccess(size, effects, relevant));
        return found with { Effects = effects, Relevant = relevant };
    }

    // The regression test for one size, and the smallest statistic that is significant.
    private (CoefficientStatistic Statistic, double Limit) At(int size)
    {
        var statistic = new CoefficientStatistic(size, _regression.Adjusted);
        return (statistic, new StudentTDistribution(statistic.DegreesOfFreedom)
            .UpperQuantile(_alternative == AlternativeHypothesis.TwoSided ? _level / 2 : _level));
    }

    // The standard error is not the same in every study. On average its square is the squared spread divided by the size less the
    // coefficients, the intercept and one: size - (adjusted + 1) - 2.
    private double GetStandardError(int size) => _regression.Spread / double.Sqrt(size - _regression.Adjusted - 3);

    private double GetPower((CoefficientStatistic Statistic, double Limit) test, double effect)
    {
        var (above, below) = GetTails(test, effect);
        return above + below;
    }

    // The chances of a significant estimate above zero and below it.
    private (double Above, double Below) GetTails((CoefficientStatistic Statistic, double Limit) test, double effect) => (
        _alternative == AlternativeHypothesis.Less ? 0 : test.Statistic.GetShareAbove(test.Limit, effect / _regression.Spread),
        _alternative == AlternativeHypothesis.Greater ? 0 : test.Statistic.GetShareAbove(test.Limit, -effect / _regression.Spread));

    // A larger study is never less likely to succeed, so double the size until it is enough and then halve the gap.
    private PlannedSize Search(double target, double ceiling, int largestSize, Func<int, double> getProbability)
    {
        var (tooSmall, enough) = (SmallestSize - 1, SmallestSize);
        var probability = getProbability(target < ceiling ? enough : largestSize);
        while (target < ceiling && probability < target && enough < largestSize)
        {
            (tooSmall, enough) = (enough, int.Min(largestSize, 2 * enough));
            probability = getProbability(enough);
        }

        var isFound = target < ceiling && probability >= target;
        while (isFound && enough - tooSmall > 1)
        {
            var middle = (tooSmall + enough) / 2;
            var atMiddle = getProbability(middle);
            (tooSmall, enough, probability) = atMiddle >= target ? (tooSmall, middle, atMiddle) : (middle, enough, probability);
        }

        return new()
        {
            Test = _means?.ToString() ?? CoefficientTest,
            Target = target,
            Status = isFound ? PlannedSizeStatus.Found
                : target < ceiling ? PlannedSizeStatus.LargestSizeTooSmall
                : PlannedSizeStatus.OutOfReach,
            Size = isFound ? enough : null,
            Probability = probability,
            Ceiling = ceiling,
            LargestSize = largestSize,
        };
    }
}
