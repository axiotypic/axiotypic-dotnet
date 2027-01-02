// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;
using StudyDesigner.Core.Forms;
using static StudyDesigner.Core.StudyText;

namespace StudyDesigner.Core.Kinds;

/// <summary>What a person thinks is true: the gain, how sure they are of it, and how much people differ.</summary>
public sealed record ExpectedGain
{
    /// <summary>The gain that is expected, in points. It starts empty, because no value is right for every study.</summary>
    public double Gain { get; init; } = double.NaN;

    /// <summary>The standard deviation of the scores in a group, or of the changes if the same people are measured twice.</summary>
    public double StandardDeviation { get; init; } = 10;

    /// <summary>Whether the gain could be something other than <see cref="Gain"/>.</summary>
    public bool GainIsUncertain { get; init; } = true;

    /// <summary>How far a plausible gain is from <see cref="Gain"/>.</summary>
    public double GainStandardDeviation { get; init; } = 3;

    /// <summary>The plausible gains, or null if the gain is not uncertain.</summary>
    internal NormalDistribution? Beliefs => GainIsUncertain ? new(Gain, GainStandardDeviation) : null;

    /// <summary>The range that the plausible gains span, or null if the inputs do not say.</summary>
    public string? DescribePlausibleGains()
    {
        if (!GainIsUncertain || !double.IsFinite(Gain + GainStandardDeviation) || GainStandardDeviation <= 0)
        {
            return null;
        }

        // 95% of a normal distribution is within 1.96 standard deviations of its mean.
        var reach = 1.96 * GainStandardDeviation;
        var (lower, upper) = RoundedPair(Gain - reach, Gain + reach);
        return $"About 95% of plausible gains are from {lower} to {upper} points.";
    }

    /// <summary>Finds what is wrong with these inputs.</summary>
    /// <param name="problems">Receives the problems.</param>
    /// <param name="smallest">The smallest gain, and the smallest standard deviation of the plausible gains.</param>
    /// <param name="range">The range that starts there, in words.</param>
    internal void Check(
        ProblemList problems, double smallest = Amounts.Smallest, string range = "from 0.001 to 100,000")
    {
        if (double.IsNaN(Gain))
        {
            problems.Add(new(nameof(Gain), "Enter the gain you expect.") { Start = "Start with the gain" });
        }
        else
        {
            problems.Require(nameof(Gain), Amounts.IsPositive(Gain, smallest),
                $"Enter a gain {range}. If lower is better, enter the improvement.");
        }

        problems.Require(nameof(StandardDeviation), Amounts.IsPositive(StandardDeviation), Amounts.Message);
        problems.Require(nameof(GainStandardDeviation), !GainIsUncertain || Amounts.IsPositive(GainStandardDeviation, smallest),
            $"Enter a number {range}.");
    }

    /// <summary>The fields for these inputs.</summary>
    /// <param name="fields">Creates the fields.</param>
    /// <param name="spread">What the standard deviation belongs to: "SD of the scores".</param>
    internal IEnumerable<FormItem> GetFields(FieldFactory<ExpectedGain> fields, string spread)
    {
        yield return new FormRow(
        [
            fields.Number(nameof(Gain), "Gain (points)", Gain, static (old, value) => old with { Gain = value }),
            fields.Number(nameof(StandardDeviation), spread, StandardDeviation,
                static (old, value) => old with { StandardDeviation = value }),
        ]);
        yield return fields.Switch(nameof(GainIsUncertain), "The gain is uncertain", GainIsUncertain,
            static (old, isOn) => old with { GainIsUncertain = isOn });
        if (GainIsUncertain)
        {
            yield return fields.Number(nameof(GainStandardDeviation), "SD of plausible gains (points)", GainStandardDeviation,
                static (old, value) => old with { GainStandardDeviation = value });
        }

        if (DescribePlausibleGains() is { } range)
        {
            yield return new FormNote(range);
        }
    }

    /// <summary>The rows of the report for these inputs.</summary>
    /// <param name="spread">What the standard deviation belongs to: "Standard deviation of scores".</param>
    internal IEnumerable<Assumption> GetAssumptions(string spread) =>
    [
        new("Expected gain", Points(Gain)),
        new("Standard deviation of plausible gains",
            GainIsUncertain ? Points(GainStandardDeviation) : "None. The gain is exactly the one that is expected."),
        new(spread, Points(StandardDeviation)),
    ];
}
