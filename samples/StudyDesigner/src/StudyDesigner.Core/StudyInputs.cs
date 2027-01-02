// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace StudyDesigner.Core;

/// <summary>
/// Everything a person enters on the page. A number is <see cref="double.NaN"/> while its box is empty, so the inputs can hold
/// anything a person can type. Only <see cref="GetProblems"/> says whether there can be results.
/// </summary>
public sealed record StudyInputs
{
    /// <summary>The smallest amount that the inputs accept, for a value that has to be above zero.</summary>
    internal const double SmallestAmount = 0.001;

    /// <summary>
    /// The smallest gain of a regression, and the smallest standard deviation of its plausible gains. An effect in a causal graph can be
    /// the product of many small ones.
    /// </summary>
    internal const double SmallestRegressionAmount = 1e-9;

    /// <summary>The largest amount that the inputs accept.</summary>
    internal const double LargestAmount = 100_000;

    private const string AmountMessage = "Enter a number from 0.001 to 100,000.";

    /// <summary>The largest number of people in each group.</summary>
    public const int LargestSize = 100_000;

    /// <summary>The largest size of a simulated study. Each one is fitted many times.</summary>
    public const int LargestSimulatedSize = 1000;

    /// <summary>The most sizes that one simulation compares.</summary>
    public const int MostSizes = 6;

    /// <summary>Who takes part.</summary>
    public StudyDesign Design { get; init; }

    /// <summary>
    /// The regression that a causal graph chose, or null if none did. <see cref="StudyDesign.Regression"/> needs it. It stays here
    /// while a person looks at another design.
    /// </summary>
    public RegressionDesign? Regression { get; init; }

    /// <summary>The gain that is expected, in points. It starts empty, because no value is right for every study.</summary>
    public double Gain { get; init; } = double.NaN;

    /// <summary>The standard deviation of the scores in a group, or of the changes if the same people are measured twice.</summary>
    public double StandardDeviation { get; init; } = 10;

    /// <summary>Whether the gain could be something other than <see cref="Gain"/>.</summary>
    public bool GainIsUncertain { get; init; } = true;

    /// <summary>How far a plausible gain is from <see cref="Gain"/>.</summary>
    public double GainStandardDeviation { get; init; } = 3;

    /// <summary>How the finished study is analyzed.</summary>
    public AnalysisKind Analysis { get; init; }

    /// <summary>What a significant result can say.</summary>
    public StudyClaim Claim { get; init; }

    /// <summary>The significance level.</summary>
    public double Level { get; init; } = 0.025;

    /// <summary>The number of people in each group that is planned.</summary>
    public double Size { get; init; } = 64;

    /// <summary>The chance of success that is wanted, in percent.</summary>
    public double TargetPercent { get; init; } = 80;

    /// <summary>The mean of the prior for the gain that the Bayesian analysis uses.</summary>
    public double PriorMean { get; init; }

    /// <summary>The standard deviation of that prior.</summary>
    public double PriorStandardDeviation { get; init; } = 5;

    /// <summary>The Bayesian analysis claims a gain if its probability is above this.</summary>
    public double ClaimAbove { get; init; } = 0.975;

    /// <summary>A 95% interval for the gain that is no wider than this is narrow.</summary>
    public double NarrowWidth { get; init; } = 7;

    /// <summary>The sizes to simulate, separated by commas.</summary>
    public string Sizes { get; init; } = "50, 70, 90";

    /// <summary>How many studies to simulate for each size and each idea of what is true.</summary>
    public double Studies { get; init; } = 200;

    /// <summary>The seed of the random numbers. The same seed gives the same results.</summary>
    public double Seed { get; init; } = 1702;

    internal double Target => TargetPercent / 100;

    internal int PlannedSize => (int)Size;

    /// <summary>The smallest study that the design allows. A regression needs people for each of its coefficients.</summary>
    internal int SmallestSize => Design == StudyDesign.Regression && Regression is { } regression ? regression.Adjusted.Length + 4 : 2;

    /// <summary>What a person has to change before there can be results. It is empty if the inputs are complete.</summary>
    public ImmutableArray<InputProblem> GetProblems()
    {
        var problems = ImmutableArray.CreateBuilder<InputProblem>();
        var (smallest, range) = Design == StudyDesign.Regression
            ? (SmallestRegressionAmount, "above 0, up to 100,000")
            : (SmallestAmount, "from 0.001 to 100,000");
        if (double.IsNaN(Gain))
        {
            problems.Add(new(nameof(Gain), "Enter the gain you expect."));
        }
        else
        {
            Require(nameof(Gain), Gain >= smallest && Gain <= LargestAmount,
                $"Enter a gain {range}. If lower is better, enter the improvement.");
        }

        Require(nameof(Design), Design != StudyDesign.Regression || Regression is not null, "Choose this design on the causal graph page.");
        Require(nameof(Analysis), Design != StudyDesign.Regression || Analysis == AnalysisKind.PValue,
            "This page plans a regression with a p-value only.");
        Require(nameof(StandardDeviation), IsPositive(StandardDeviation), AmountMessage);
        Require(nameof(GainStandardDeviation),
            !GainIsUncertain || (GainStandardDeviation >= smallest && GainStandardDeviation <= LargestAmount), $"Enter a number {range}.");
        if (Analysis == AnalysisKind.PValue)
        {
            Require(nameof(Level), Level is >= 1e-6 and < 0.5, "Enter a level above 0 and below 0.5.");
            Require(nameof(Size), IsWhole(Size, SmallestSize, LargestSize),
                $"Enter a whole number from {SmallestSize} to {Count(LargestSize)}.");
            Require(nameof(TargetPercent), Target > Level && TargetPercent <= 99.9, "Enter a target above the level, up to 99.9.");
        }
        else
        {
            Require(nameof(PriorMean), double.Abs(PriorMean) <= LargestAmount, "Enter a number up to 100,000.");
            Require(nameof(PriorStandardDeviation), IsPositive(PriorStandardDeviation), AmountMessage);
            Require(nameof(ClaimAbove), ClaimAbove is >= 0.5 and <= 0.999, "Enter a probability from 0.5 to 0.999.");
            Require(nameof(NarrowWidth), IsPositive(NarrowWidth), AmountMessage);
            Require(nameof(Sizes), !GetSizes().IsEmpty,
                $"Enter up to {MostSizes} whole numbers from 2 to {Count(LargestSimulatedSize)}, separated by commas.");
            Require(nameof(Studies), IsWhole(Studies, 20, 10_000), "Enter a whole number from 20 to 10,000.");
            Require(nameof(Seed), IsWhole(Seed, 0, int.MaxValue), "Enter a whole number from 0.");
            Require(nameof(TargetPercent), TargetPercent is >= 1 and <= 99.9, "Enter a target from 1 to 99.9.");
        }

        return problems.ToImmutable();

        void Require(string field, bool isMet, string message)
        {
            if (!isMet)
            {
                problems.Add(new(field, message));
            }
        }
    }

    /// <summary>The sizes to simulate, from small to large. It is empty if the text is not a list of sizes.</summary>
    public ImmutableArray<int> GetSizes()
    {
        var sizes = new SortedSet<int>();
        foreach (var part in (Sizes ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var size)
                || size is < 2 or > LargestSimulatedSize)
            {
                return [];
            }

            sizes.Add(size);
        }

        return sizes.Count > MostSizes ? [] : [.. sizes];
    }

    private static bool IsPositive(double value) => value is >= SmallestAmount and <= LargestAmount;

    private static bool IsWhole(double value, int smallest, int largest) =>
        value >= smallest && value <= largest && double.IsInteger(value);

    private static string Count(int value) => value.ToString("N0", CultureInfo.InvariantCulture);
}
