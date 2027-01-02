// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Forms;
using static StudyDesigner.Core.StudyText;

namespace StudyDesigner.Core.Kinds;

/// <summary>What a person needs from a study, apart from a significant result: a gain that matters and a narrow interval.</summary>
public sealed record StudyGoals
{
    /// <summary>The smallest true gain that counts as a success, in points. Zero counts every gain.</summary>
    public double GainThatMatters { get; init; }

    /// <summary>An interval for the gain that is no wider than this is narrow, in points.</summary>
    public double NarrowWidth { get; init; } = 7;

    /// <summary>Finds what is wrong with these inputs.</summary>
    /// <param name="problems">Receives the problems.</param>
    /// <param name="usesGain">Whether the study has a probability of success, which depends on the gain that matters.</param>
    /// <param name="usesWidth">Whether the analysis gives an interval with two ends.</param>
    internal void Check(ProblemList problems, bool usesGain, bool usesWidth)
    {
        problems.Require(nameof(GainThatMatters), !usesGain || GainThatMatters is >= 0 and <= Amounts.Largest,
            "Enter a number from 0 to 100,000. With 0, every gain counts.");
        problems.Require(nameof(NarrowWidth), !usesWidth || Amounts.IsPositive(NarrowWidth), Amounts.Message);
    }

    /// <summary>The fields for the goals that the study uses.</summary>
    internal IEnumerable<FormItem> GetFields(FieldFactory<StudyGoals> fields, bool usesGain, bool usesWidth)
    {
        if (usesGain)
        {
            yield return fields.Number(nameof(GainThatMatters), "Smallest gain that matters (points)", GainThatMatters,
                static (old, value) => old with { GainThatMatters = value });
        }

        if (usesWidth)
        {
            yield return fields.Number(nameof(NarrowWidth), "A narrow interval is at most (points)", NarrowWidth,
                static (old, value) => old with { NarrowWidth = value });
        }
    }

    /// <summary>The rows of the report for the goals that the study uses.</summary>
    internal IEnumerable<Assumption> GetAssumptions(bool usesGain, bool usesWidth)
    {
        if (usesGain)
        {
            yield return new("Smallest gain that matters", GainThatMatters == 0 ? "Every gain counts." : Points(GainThatMatters));
        }

        if (usesWidth)
        {
            yield return new("A narrow interval is", $"at most {Points(NarrowWidth)}");
        }
    }
}
