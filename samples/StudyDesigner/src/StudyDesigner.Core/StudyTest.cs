// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

namespace StudyDesigner.Core;

/// <summary>
/// The t test of a planned study. Axiotypic.Statistics plans the tests of one and two means. A regression with other variables
/// has a t test for the coefficient of the cause, and this type brings it into the form of a test of one mean.
/// </summary>
internal sealed class StudyTest
{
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

    public double GetPower(int size, double effect)
    {
        var (test, people) = At(size);
        return test.GetPower(people, effect);
    }

    public PlannedTTestResult GetResult(int size, double effect)
    {
        var (test, people) = At(size);
        return test.GetResult(people, effect) with { Size = size };
    }

    public double FindEffect(int size, double target)
    {
        var (test, people) = At(size);
        return test.FindEffect(people, target);
    }

    public double GetProbabilityOfSuccess(int size, ContinuousDistribution effects)
    {
        var (test, people) = At(size);
        return test.GetProbabilityOfSuccess(people, effects);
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

    public PlannedSize FindSize(double target, ContinuousDistribution effects, int largestSize)
    {
        if (_means is not null)
        {
            return _means.FindSize(target, effects, largestSize);
        }

        var found = Search(
            target, effects.UpperProbability(0), largestSize, size => GetProbabilityOfSuccess(size, effects));
        return found with { Effects = effects };
    }

    // The people vary in the other variables too, so the standard error is not the same in every study. On average its square is
    // the squared spread divided by the size less the coefficients, the intercept and one: size - (adjusted + 1) - 2. The test
    // has size - (adjusted + 2) degrees of freedom. A test of one mean with one more person than that has the same ones, and the
    // same standard error if the standard deviation is as follows.
    private (PlannedTTest Test, int Size) At(int size)
    {
        if (_means is not null)
        {
            return (_means, size);
        }

        var people = size - _regression.Adjusted - 1;
        var deviation = _regression.Spread * double.Sqrt(people / (people - 2.0));
        return (PlannedTTest.OneSample(deviation, _alternative, _level), people);
    }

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
            Test = "Test of a regression coefficient",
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
