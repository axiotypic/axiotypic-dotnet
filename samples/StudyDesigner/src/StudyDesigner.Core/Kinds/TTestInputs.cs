// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Forms;
using static StudyDesigner.Core.StudyText;

namespace StudyDesigner.Core.Kinds;

/// <summary>A t test that a person plans, and the size of its study.</summary>
public sealed record TTestInputs
{
    /// <summary>The largest size of a study.</summary>
    public const int LargestSize = 100_000;

    /// <summary>What a significant result can say.</summary>
    public StudyClaim Claim { get; init; }

    /// <summary>The significance level.</summary>
    public double Level { get; init; } = 0.025;

    /// <summary>The size that is planned. The kind of study says what it counts.</summary>
    public double Size { get; init; } = 64;

    internal int PlannedSize => (int)Size;

    /// <summary>Whether the test has an interval with two ends. That of a one-sided test has only one, so it has no width.</summary>
    internal bool HasWidth => Claim == StudyClaim.GainOrLoss;

    /// <summary>Finds what is wrong with these inputs.</summary>
    /// <param name="problems">Receives the problems.</param>
    /// <param name="smallestSize">The smallest study that has a t test.</param>
    /// <param name="target">The chance that the test should have. It has to be above the level.</param>
    internal void Check(ProblemList problems, int smallestSize, TargetChance target)
    {
        problems.Require(nameof(Level), Level is >= 1e-6 and < 0.5, "Enter a level above 0 and below 0.5.");
        problems.Require(nameof(Size), Amounts.IsWhole(Size, smallestSize, LargestSize),
            $"Enter a whole number from {smallestSize} to {Count(LargestSize)}.");
        problems.Require(nameof(TargetChance.TargetPercent), target.Target > Level && target.TargetPercent <= 99.9,
            "Enter a target above the level, up to 99.9.");
    }

    /// <summary>The fields for the analysis.</summary>
    internal IEnumerable<FormItem> GetAnalysisFields(FieldFactory<TTestInputs> fields) =>
    [
        fields.Choice(nameof(Claim), "Claim", ["Gains only (one-sided)", "Gains or losses (two-sided)"], (int)Claim,
            static (old, claim) => old with { Claim = (StudyClaim)claim }),
        fields.Number(nameof(Level), "Significance level", Level, static (old, value) => old with { Level = value }),
    ];

    /// <summary>The section for the size, the target and the goals.</summary>
    internal FormSection GetSizeSection(
        FieldFactory<TTestInputs> fields, SizeWords words, NumberField target, IEnumerable<FormItem> goals) => new("Size and target",
    [
        fields.Number(nameof(Size), words.Name, Size, static (old, value) => old with { Size = value })
            with { IsWhole = true, Slider = (2, 200) },
        target,
        .. goals,
    ]);

    /// <summary>The rows of the report for these inputs.</summary>
    /// <param name="words">The words for the size.</param>
    /// <param name="tested">What the test is about, after the name of the test.</param>
    internal IEnumerable<Assumption> GetAssumptions(SizeWords words, string tested = "") =>
    [
        new("Analysis", (Claim == StudyClaim.GainOnly ? "One-sided t test" : "Two-sided t test") + tested),
        new("Significance level", Entered(Level)),
        new(words.Name, Count(PlannedSize)),
    ];
}
