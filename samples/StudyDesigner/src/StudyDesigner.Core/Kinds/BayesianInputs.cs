// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using StudyDesigner.Core.Forms;
using static StudyDesigner.Core.StudyText;

namespace StudyDesigner.Core.Kinds;

/// <summary>A Bayesian analysis of a gain, and how to simulate its studies.</summary>
public sealed record BayesianInputs
{
    /// <summary>The largest size of a simulated study. Each one is fitted many times.</summary>
    public const int LargestSize = 1000;

    /// <summary>The most sizes that one simulation compares.</summary>
    public const int MostSizes = 6;

    /// <summary>The mean of the prior for the gain.</summary>
    public double PriorMean { get; init; }

    /// <summary>The standard deviation of that prior.</summary>
    public double PriorStandardDeviation { get; init; } = 5;

    /// <summary>The analysis claims a gain if its probability is above this.</summary>
    public double ClaimAbove { get; init; } = 0.975;

    /// <summary>A 95% interval for the gain that is no wider than this is narrow.</summary>
    public double NarrowWidth { get; init; } = 7;

    /// <summary>The sizes to simulate, separated by commas.</summary>
    public string Sizes { get; init; } = "50, 70, 90";

    /// <summary>How many studies to simulate for each size and each idea of what is true.</summary>
    public double Studies { get; init; } = 200;

    /// <summary>The seed of the random numbers. The same seed gives the same results.</summary>
    public double Seed { get; init; } = 1702;

    /// <summary>The sizes to simulate, from small to large. It is empty if the text is not a list of sizes.</summary>
    public ImmutableArray<int> GetSizes()
    {
        var sizes = new SortedSet<int>();
        foreach (var part in (Sizes ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var size) || size is < 2 or > LargestSize)
            {
                return [];
            }

            sizes.Add(size);
        }

        return sizes.Count > MostSizes ? [] : [.. sizes];
    }

    /// <summary>Finds what is wrong with these inputs.</summary>
    /// <param name="problems">Receives the problems.</param>
    /// <param name="target">The chance that the studies should have.</param>
    internal void Check(ProblemList problems, TargetChance target)
    {
        problems.Require(nameof(PriorMean), double.Abs(PriorMean) <= Amounts.Largest, "Enter a number up to 100,000.");
        problems.Require(nameof(PriorStandardDeviation), Amounts.IsPositive(PriorStandardDeviation), Amounts.Message);
        problems.Require(nameof(ClaimAbove), ClaimAbove is >= 0.5 and <= 0.999, "Enter a probability from 0.5 to 0.999.");
        problems.Require(nameof(NarrowWidth), Amounts.IsPositive(NarrowWidth), Amounts.Message);
        problems.Require(nameof(Sizes), !GetSizes().IsEmpty,
            $"Enter up to {MostSizes} whole numbers from 2 to {Count(LargestSize)}, separated by commas.");
        problems.Require(nameof(Studies), Amounts.IsWhole(Studies, 20, 10_000), "Enter a whole number from 20 to 10,000.");
        problems.Require(nameof(Seed), Amounts.IsWhole(Seed, 0, int.MaxValue), "Enter a whole number from 0.");
        problems.Require(nameof(TargetChance.TargetPercent), target.TargetPercent is >= 1 and <= 99.9,
            "Enter a target from 1 to 99.9.");
    }

    /// <summary>The fields for the analysis.</summary>
    internal IEnumerable<FormItem> GetAnalysisFields(FieldFactory<BayesianInputs> fields) =>
    [
        new FormRow(
        [
            fields.Number(nameof(PriorMean), "Prior mean", PriorMean, static (old, value) => old with { PriorMean = value }),
            fields.Number(nameof(PriorStandardDeviation), "Prior SD", PriorStandardDeviation,
                static (old, value) => old with { PriorStandardDeviation = value }),
        ]),
        fields.Number(nameof(ClaimAbove), "Claim a gain if its probability is above", ClaimAbove,
            static (old, value) => old with { ClaimAbove = value }),
        fields.Number(nameof(NarrowWidth), "A narrow interval is at most (points)", NarrowWidth,
            static (old, value) => old with { NarrowWidth = value }),
    ];

    /// <summary>The section for the simulation and the target.</summary>
    internal FormSection GetSimulationSection(FieldFactory<BayesianInputs> fields, SizeWords words, NumberField target) =>
        new("Sizes and simulation",
        [
            fields.List(nameof(Sizes), words.Name + ", separated by commas", Sizes, static (old, text) => old with { Sizes = text }),
            new FormRow(
            [
                fields.Number(nameof(Studies), "Studies per size", Studies, static (old, value) => old with { Studies = value })
                    with { IsWhole = true },
                fields.Number(nameof(Seed), "Seed", Seed, static (old, value) => old with { Seed = value })
                    with { IsWhole = true },
            ]),
            target,
        ]);

    /// <summary>The rows of the report for these inputs.</summary>
    internal IEnumerable<Assumption> GetAssumptions() =>
    [
        new("Analysis", "Bayesian model"),
        new("Prior for the gain", $"Normal, mean {Entered(PriorMean)}, SD {Entered(PriorStandardDeviation)}"),
        new("Claims a gain if", $"its probability is above {Entered(ClaimAbove)}"),
        new("A narrow interval is", $"at most {Points(NarrowWidth)}"),
        new("Simulated studies", $"{Count((int)Studies)} for each size and truth, with seed {Seed.ToString("F0", Culture)}"),
    ];
}
