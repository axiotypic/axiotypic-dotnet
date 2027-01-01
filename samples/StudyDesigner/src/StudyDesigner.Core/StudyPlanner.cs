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

    private (StudyInputs Inputs, PlannedSize Power, PlannedSize? Success)? _sizes;
    private (StudyInputs Inputs, int LargestSize, ImmutableArray<SizePoint> Points)? _curve;

    /// <summary>Plans the study.</summary>
    /// <param name="inputs">Inputs for a p-value without problems.</param>
    /// <param name="cancellationToken">Stops the work between its parts.</param>
    public StudyPlan Plan(StudyInputs inputs, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs.Analysis != AnalysisKind.PValue || inputs.GetProblems() is not [])
        {
            throw new ArgumentException("The inputs are not complete, or they are not for a p-value.", nameof(inputs));
        }

        var size = inputs.PlannedSize;
        var test = CreateTest(inputs, inputs.StandardDeviation);
        var successTest = CreateSuccessTest(inputs);
        var beliefs = inputs.GainIsUncertain ? new NormalDistribution(inputs.Gain, inputs.GainStandardDeviation) : null;
        var planned = test.GetResult(size, inputs.Gain);
        var (sizeForPower, sizeForSuccess) = FindSizes(inputs, test, successTest, beliefs);
        cancellationToken.ThrowIfCancellationRequested();

        var bySize = GetCurve(inputs, LargestShownSize(size, sizeForPower, sizeForSuccess), test, successTest, beliefs,
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var (smaller, larger) = (0.8 * inputs.StandardDeviation, 1.2 * inputs.StandardDeviation);
        var (steadier, noisier) = (CreateTest(inputs, smaller), CreateTest(inputs, larger));
        var largestGain = NiceNumber.AtLeast(double.Max(1.4 * inputs.Gain, 1.5 * noisier.FindEffect(size, 0.95)));
        return new()
        {
            Inputs = inputs,
            Planned = planned,
            Precisions = test.GetPrecisions(size),
            CriticalEstimate =
                planned.StandardError * new StudentTDistribution(planned.DegreesOfFreedom).UpperQuantile(GainLevel(inputs)),
            SmallestGain = test.FindEffect(size, inputs.Target),
            SizeForPower = sizeForPower,
            ProbabilityOfSuccess = beliefs is null ? null : successTest.GetProbabilityOfSuccess(size, beliefs),
            SizeForSuccess = sizeForSuccess,
            ShareBelowZero = beliefs?.CumulativeProbability(0) ?? 0,
            BySize = bySize,
            SmallerSpread = smaller,
            LargerSpread = larger,
            PowerWithLargerSpread = noisier.GetPower(size, inputs.Gain),
            ByGain = [.. Grid.Between(0, largestGain, 61).Select(gain => new GainPoint(
                gain, steadier.GetPower(size, gain), test.GetPower(size, gain), noisier.GetPower(size, gain)))],
            PlausibleGains = beliefs is null ? [] : GetPlausibleGains(size, successTest, beliefs),
        };
    }

    // A two-sided test splits its level between gains and losses, so this is the chance of a false gain in both cases.
    private static double GainLevel(StudyInputs inputs) =>
        inputs.Claim == StudyClaim.GainOnly ? inputs.Level : inputs.Level / 2;

    private static StudyTest CreateTest(StudyInputs inputs, double standardDeviation) => CreateTest(inputs,
        standardDeviation,
        inputs.Claim == StudyClaim.GainOnly ? AlternativeHypothesis.Greater : AlternativeHypothesis.TwoSided,
        inputs.Level);

    // Success is a claim of a gain that is there. A two-sided test claims a gain exactly when the one-sided test at half its
    // level does, and only the one-sided test has a probability of success.
    private static StudyTest CreateSuccessTest(StudyInputs inputs) =>
        CreateTest(inputs, inputs.StandardDeviation, AlternativeHypothesis.Greater, GainLevel(inputs));

    private static StudyTest CreateTest(
        StudyInputs inputs, double standardDeviation, AlternativeHypothesis alternative, double level) => inputs.Design switch
        {
            StudyDesign.Regression => StudyTest.ForRegression(standardDeviation * inputs.Regression!.Spread,
                inputs.Regression.Adjusted.Length, alternative, level),
            StudyDesign.Paired => StudyTest.ForMeans(PlannedTTest.Paired(standardDeviation, alternative, level)),
            StudyDesign.OneGroup => StudyTest.ForMeans(PlannedTTest.OneSample(standardDeviation, alternative, level)),
            _ => StudyTest.ForMeans(PlannedTTest.TwoSample(standardDeviation, alternative, level)),
        };

    private (PlannedSize Power, PlannedSize? Success) FindSizes(
        StudyInputs inputs, StudyTest test, StudyTest successTest, NormalDistribution? beliefs)
    {
        // The needed sizes do not depend on the planned size.
        var key = inputs with { Size = 0 };
        if (_sizes is not { } known || known.Inputs != key)
        {
            known = (key, test.FindSize(inputs.Target, inputs.Gain, LargestSize),
                beliefs is null ? null : successTest.FindSize(inputs.Target, beliefs, LargestSize));
            _sizes = known;
        }

        return (known.Power, known.Success);
    }

    private ImmutableArray<SizePoint> GetCurve(StudyInputs inputs, int largestSize, StudyTest test, StudyTest successTest,
        NormalDistribution? beliefs, CancellationToken cancellationToken)
    {
        var key = inputs with { Size = 0, TargetPercent = 0 };
        if (_curve is not { } known || known.Inputs != key || known.LargestSize != largestSize)
        {
            // A point of a regression is an average of several integrals, so calculate the points at the same time.
            ImmutableArray<SizePoint> points = [.. Grid.Sizes(inputs.SmallestSize, largestSize, CurvePoints)
                .AsParallel().AsOrdered().WithCancellation(cancellationToken)
                .Select(size => new SizePoint(size, test.GetPower(size, inputs.Gain),
                    beliefs is null ? null : successTest.GetProbabilityOfSuccess(size, beliefs)))];
            known = (key, largestSize, points);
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
