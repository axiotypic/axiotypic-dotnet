// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Distributions;

namespace StudyDesigner.Core;

/// <summary>
/// Plans a study with a t test. It keeps the results that do not change while a person drags the size. One planner serves one
/// caller at a time.
/// </summary>
public sealed class StudyPlanner
{
    private const int CurvePoints = 80;

    /// <summary>The largest size that the search for a size tries.</summary>
    internal const int LargestSize = 1_000_000;

    private (TTestStudy Study, PlannedSize Power, PlannedSize? Success)? _sizes;
    private (TTestStudy Study, int LargestSize, ImmutableArray<SizePoint> Points)? _curve;

    /// <summary>Plans the study.</summary>
    /// <param name="study">The study.</param>
    /// <param name="cancellationToken">Stops the work between its parts.</param>
    public StudyPlan Plan(TTestStudy study, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(study);
        var size = study.TTest.PlannedSize;
        var test = study.CreateTest();
        var successTest = CreateSuccessTest(study);
        var beliefs = study.Expected.Beliefs;
        var planned = test.GetResult(size, study.Expected.Gain);
        var (sizeForPower, sizeForSuccess) = FindSizes(study, test, successTest, beliefs);
        cancellationToken.ThrowIfCancellationRequested();

        var bySize = GetCurve(study, LargestShownSize(size, sizeForPower, sizeForSuccess), test, successTest, beliefs,
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var (smaller, larger) = (0.8 * study.Expected.StandardDeviation, 1.2 * study.Expected.StandardDeviation);
        var (steadier, noisier) = (study.CreateTest(smaller), study.CreateTest(larger));
        var largestGain = NiceNumber.AtLeast(double.Max(1.4 * study.Expected.Gain, 1.5 * noisier.FindEffect(size, 0.95)));
        return new()
        {
            Study = study,
            Planned = planned,
            CriticalEstimate =
                planned.StandardError * new StudentTDistribution(planned.DegreesOfFreedom).UpperQuantile(GainLevel(study)),
            SmallestGain = test.FindEffect(size, study.Target.Target),
            SizeForPower = sizeForPower,
            ProbabilityOfSuccess = beliefs is null ? null : successTest.GetProbabilityOfSuccess(size, beliefs),
            SizeForSuccess = sizeForSuccess,
            ShareBelowZero = beliefs?.CumulativeProbability(0) ?? 0,
            BySize = bySize,
            SmallerSpread = smaller,
            LargerSpread = larger,
            PowerWithLargerSpread = noisier.GetPower(size, study.Expected.Gain),
            ByGain = [.. Grid.Between(0, largestGain, 61).Select(gain => new GainPoint(
                gain, steadier.GetPower(size, gain), test.GetPower(size, gain), noisier.GetPower(size, gain)))],
            PlausibleGains = beliefs is null ? [] : GetPlausibleGains(size, successTest, beliefs),
        };
    }

    // A two-sided test splits its level between gains and losses, so this is the chance of a false gain in both cases.
    private static double GainLevel(TTestStudy study) =>
        study.TTest.Claim == StudyClaim.GainOnly ? study.TTest.Level : study.TTest.Level / 2;

    // Success is a claim of a gain that is there. A two-sided test claims a gain exactly when the one-sided test at half its
    // level does, and only the one-sided test has a probability of success.
    private static StudyTest CreateSuccessTest(TTestStudy study) =>
        study.Design.CreateTest(study.Expected.StandardDeviation, AlternativeHypothesis.Greater, GainLevel(study));

    private (PlannedSize Power, PlannedSize? Success) FindSizes(
        TTestStudy study, StudyTest test, StudyTest successTest, NormalDistribution? beliefs)
    {
        // The needed sizes do not depend on the planned size.
        var key = study with { TTest = study.TTest with { Size = 0 } };
        if (_sizes is not { } known || known.Study != key)
        {
            known = (key, test.FindSize(study.Target.Target, study.Expected.Gain, LargestSize),
                beliefs is null ? null : successTest.FindSize(study.Target.Target, beliefs, LargestSize));
            _sizes = known;
        }

        return (known.Power, known.Success);
    }

    private ImmutableArray<SizePoint> GetCurve(TTestStudy study, int largestSize, StudyTest test, StudyTest successTest,
        NormalDistribution? beliefs, CancellationToken cancellationToken)
    {
        var key = study with { TTest = study.TTest with { Size = 0 }, Target = new() };
        if (_curve is not { } known || known.Study != key || known.LargestSize != largestSize)
        {
            var points = ImmutableArray.CreateBuilder<SizePoint>();
            foreach (var size in Grid.Sizes(test.SmallestSize, largestSize, CurvePoints))
            {
                cancellationToken.ThrowIfCancellationRequested();
                points.Add(new(size, test.GetPower(size, study.Expected.Gain),
                    beliefs is null ? null : successTest.GetProbabilityOfSuccess(size, beliefs)));
            }

            known = (key, largestSize, points.ToImmutable());
            _curve = known;
        }

        return known.Points;
    }

    // Show the planned size and the needed sizes. Leave out one that is so large that the others would crowd at the left.
    private static int LargestShownSize(int planned, PlannedSize power, PlannedSize? success)
    {
        var largest = planned;
        foreach (var needed in new[] { power.Size, success?.Size })
        {
            if (needed is { } size && size <= 10L * largest)
            {
                largest = int.Max(largest, size);
            }
        }

        return (int)NiceNumber.AtLeast(double.Max(10, 1.35 * largest));
    }

    private static ImmutableArray<PlausibleGain> GetPlausibleGains(int size, StudyTest test, NormalDistribution beliefs)
    {
        var reach = 3.4 * beliefs.StandardDeviation;
        var gains = Grid.Between(beliefs.Mean - reach, beliefs.Mean + reach, 121).ToList();

        // The part that is found starts exactly at zero, so the curve needs a point there.
        if (gains[0] < 0 && !gains.Contains(0))
        {
            gains.Insert(gains.FindIndex(gain => gain > 0), 0);
        }

        return [.. gains.Select(gain =>
        {
            var density = beliefs.Density(gain);
            return new PlausibleGain(gain, density, gain <= 0 ? 0 : density * test.GetPower(size, gain));
        })];
    }
}
