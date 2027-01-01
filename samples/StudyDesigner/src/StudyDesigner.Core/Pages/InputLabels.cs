// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using StudyDesigner.Core.Causal;
using static StudyDesigner.Core.StudyText;

namespace StudyDesigner.Core.Pages;

/// <summary>The words next to the inputs that depend on other inputs.</summary>
public static class InputLabels
{
    /// <summary>
    /// The name of each <see cref="StudyDesign"/> that a person can choose, in the order of its values. The last one needs a
    /// regression from the causal graph page.
    /// </summary>
    /// <param name="inputs">The inputs, complete or not.</param>
    public static ImmutableArray<string> GetDesigns(StudyInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return [.. Enum.GetValues<StudyDesign>().Where(design => design != StudyDesign.Regression || inputs.Regression is not null)
            .Select(StudyText.Name)];
    }

    /// <summary>What a gain is in a regression from the causal graph page, or null for another design.</summary>
    /// <param name="inputs">The inputs, complete or not.</param>
    public static string? Regression(StudyInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs is not { Design: StudyDesign.Regression, Regression: { } regression })
        {
            return null;
        }

        var alike = regression.Adjusted.IsEmpty
            ? ""
            : $" among people with the same {GraphText.List([.. regression.Adjusted.Select(GraphText.InSentence)])}";
        var (cause, outcome) = (GraphText.InSentence(regression.Cause), GraphText.InSentence(regression.Outcome));
        return regression.LowersOutcome
            ? $"The gain is how far one SD more {cause} lowers {outcome}{alike}."
            : $"The gain is what one SD more {cause} adds to {outcome}{alike}.";
    }

    /// <summary>The name of the size: people per group, or people.</summary>
    /// <param name="design">Who takes part.</param>
    public static string Size(StudyDesign design) => SizeName(design);

    /// <summary>What the standard deviation belongs to.</summary>
    /// <param name="design">Who takes part.</param>
    public static string Spread(StudyDesign design) => design == StudyDesign.Paired ? "SD of the changes" : "SD of the scores";

    /// <summary>The range that the plausible gains span, or null if the inputs do not say.</summary>
    /// <param name="inputs">The inputs, complete or not.</param>
    public static string? PlausibleGains(StudyInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (!inputs.GainIsUncertain || !double.IsFinite(inputs.Gain + inputs.GainStandardDeviation)
            || inputs.GainStandardDeviation <= 0)
        {
            return null;
        }

        // 95% of a normal distribution is within 1.96 standard deviations of its mean.
        var reach = 1.96 * inputs.GainStandardDeviation;
        var (lower, upper) = RoundedPair(inputs.Gain - reach, inputs.Gain + reach);
        return $"About 95% of plausible gains are from {lower} to {upper} points.";
    }
}
