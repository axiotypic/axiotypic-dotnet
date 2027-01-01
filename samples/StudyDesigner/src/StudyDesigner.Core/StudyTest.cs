// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

namespace StudyDesigner.Core;

/// <summary>
/// The t test of a planned study. Axiotypic.Statistics plans the tests of one and two means. A regression with other variables
/// has a t test for the coefficient of the cause, and this type brings it into the form of tests of one mean.
/// </summary>
internal sealed class StudyTest
{
    private const string Name = "Test of a regression coefficient";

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

    public double GetPower(int size, double effect) => GetPower(GetPrecisions(size), size, effect);

    public PlannedTTestResult GetResult(int size, double effect)
    {
        if (_means is not null)
        {
            return _means.GetResult(size, effect);
        }

        // The last two are averages over the significant results only, so a study counts as much as its power.
        var (test, people) = CreateTest(size, 1);
        var precisions = GetPrecisions(size);
        var power = GetPower(precisions, size, effect);
        return test.GetResult(people, effect) with
        {
            Test = Name,
            Size = size,
            Power = power,
            WrongSignRate = AverageSignificant(result => result.WrongSignRate),
            Exaggeration = AverageSignificant(result => result.Exaggeration),
        };

        double AverageSignificant(Func<PlannedTTestResult, double> getValue) => Average(precisions, size, (test, people) =>
        {
            var result = test.GetResult(people, effect);
            return result.Power * getValue(result);
        }) / power;
    }

    public double FindEffect(int size, double target)
    {
        var (test, people) = CreateTest(size, 1);
        var close = test.FindEffect(people, target);
        if (_means is not null)
        {
            return close;
        }

        // The effect that a study with the usual standard error finds is close to the answer.
        var precisions = GetPrecisions(size);
        var largest = 2.0;
        while (GetPower(precisions, size, largest * close) < target)
        {
            largest *= 2;
        }

        return close * RootFinding.Brent(factor => GetPower(precisions, size, factor * close) - target, 0, largest).X;
    }

    public double GetProbabilityOfSuccess(int size, ContinuousDistribution effects) =>
        GetProbabilityOfSuccess(GetPrecisions(size), size, effects);

    /// <summary>How precise a study of this size could be.</summary>
    public ImmutableArray<StudyPrecision> GetPrecisions(int size) =>
        _means is null ? StudyPrecision.ForRegression(GetPeople(size)) : StudyPrecision.Usual;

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
        var found = Search(target, isReachable ? 1 : _level, largestSize,
            (precisions, size) => GetPower(precisions, size, effect));
        return found with { Effect = effect };
    }

    public PlannedSize FindSize(double target, ContinuousDistribution effects, int largestSize)
    {
        if (_means is not null)
        {
            return _means.FindSize(target, effects, largestSize);
        }

        var found = Search(target, effects.UpperProbability(0), largestSize,
            (precisions, size) => GetProbabilityOfSuccess(precisions, size, effects));
        return found with { Effects = effects };
    }

    // The shares add up to one except for rounding, and a chance cannot be larger.
    private double GetPower(ImmutableArray<StudyPrecision> precisions, int size, double effect) =>
        double.Min(1, Average(precisions, size, (test, people) => test.GetPower(people, effect)));

    private double GetProbabilityOfSuccess(
        ImmutableArray<StudyPrecision> precisions, int size, ContinuousDistribution effects) =>
        double.Min(1, Average(precisions, size, (test, people) => test.GetProbabilityOfSuccess(people, effects)));

    private double Average(ImmutableArray<StudyPrecision> precisions, int size, Func<PlannedTTest, int, double> getValue) =>
        precisions.Sum(precision =>
        {
            var (test, people) = CreateTest(size, precision.Precision);
            return precision.Share * getValue(test, people);
        });

    // The regression has size - (adjusted + 2) degrees of freedom. A test of one mean with one more person than that has the same
    // ones, and the same standard error if the standard deviation is as follows. On average, the square of the standard error is the
    // squared spread divided by two less than these people, and the root of that is the usual standard error.
    private (PlannedTTest Test, int Size) CreateTest(int size, double precision)
    {
        if (_means is not null)
        {
            return (_means, size);
        }

        var people = GetPeople(size);
        var deviation = _regression.Spread * double.Sqrt(people / (people - 2.0)) / precision;
        return (PlannedTTest.OneSample(deviation, _alternative, _level), people);
    }

    private int GetPeople(int size) => size - _regression.Adjusted - 1;

    // A larger study is never less likely to succeed. The usual standard error alone gives a close size with less work, so start
    // there.
    private PlannedSize Search(
        double target, double ceiling, int largestSize, Func<ImmutableArray<StudyPrecision>, int, double> getProbability)
    {
        var (size, probability) = target < ceiling
            ? FindFirst(FindFirst(SmallestSize, size => getProbability(StudyPrecision.Usual, size)).Size, GetExactly)
            : (largestSize, GetExactly(largestSize));
        var isFound = target < ceiling && probability >= target;
        return new()
        {
            Test = Name,
            Target = target,
            Status = isFound ? PlannedSizeStatus.Found
                : target < ceiling ? PlannedSizeStatus.LargestSizeTooSmall
                : PlannedSizeStatus.OutOfReach,
            Size = isFound ? size : null,
            Probability = probability,
            Ceiling = ceiling,
            LargestSize = largestSize,
        };

        double GetExactly(int size) => getProbability(GetPrecisions(size), size);

        // Goes up until the size is enough, or down until it is too small, with steps that double. Then it halves the gap.
        (int Size, double Probability) FindFirst(int start, Func<int, double> get)
        {
            var (tooSmall, enough, atEnough) = (SmallestSize - 1, start, get(start));
            var goesUp = atEnough < target;
            for (var step = 1L; goesUp && atEnough < target && enough < largestSize; step *= 2)
            {
                (tooSmall, enough) = (enough, (int)long.Min(largestSize, enough + step));
                atEnough = get(enough);
            }

            for (var step = 1; !goesUp && enough > tooSmall + 1; step *= 2)
            {
                var lower = int.Max(SmallestSize, enough - step);
                var atLower = get(lower);
                if (atLower < target)
                {
                    tooSmall = lower;
                    break;
                }

                (enough, atEnough) = (lower, atLower);
            }

            while (atEnough >= target && enough - tooSmall > 1)
            {
                var middle = (tooSmall + enough) / 2;
                var atMiddle = get(middle);
                (tooSmall, enough, atEnough) = atMiddle >= target ? (tooSmall, middle, atMiddle) : (middle, enough, atEnough);
            }

            return (enough, atEnough);
        }
    }
}
