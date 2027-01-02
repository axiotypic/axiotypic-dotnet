// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using StudyDesigner.Core.Causal;

namespace StudyDesigner.Core;

/// <summary>A regression that a causal graph chose. It finds the effect of a cause among people who are alike in other ways.</summary>
/// <param name="Cause">The name of the cause. A gain is for one standard deviation more of it.</param>
/// <param name="Outcome">The name of the outcome.</param>
/// <param name="Adjusted">The names of the other variables in the regression.</param>
/// <param name="Spread">
/// The spread of the outcome divided by the spread of the cause, both in their own standard deviations and after the regression
/// has used the other variables.
/// </param>
/// <param name="LowersOutcome">Whether more of the cause lowers the outcome. A gain is then a lower outcome.</param>
public sealed record RegressionDesign(
    string Cause, string Outcome, ImmutableArray<string> Adjusted, double Spread, bool LowersOutcome = false)
{
    /// <summary>What a gain is: what one standard deviation more of the cause does to the outcome.</summary>
    public string DescribeGain()
    {
        var alike = Adjusted.IsEmpty
            ? ""
            : $" among people with the same {GraphText.List([.. Adjusted.Select(GraphText.InSentence)])}";
        var (cause, outcome) = (GraphText.InSentence(Cause), GraphText.InSentence(Outcome));
        return LowersOutcome
            ? $"The gain is how far one SD more {cause} lowers {outcome}{alike}."
            : $"The gain is what one SD more {cause} adds to {outcome}{alike}.";
    }

    /// <summary>The regression in the style of R: "score ~ tutoring + prior grade".</summary>
    public string ToFormula() =>
        $"{GraphText.InSentence(Outcome)} ~ {string.Join(" + ", Adjusted.Prepend(Cause).Select(GraphText.InSentence))}";
}
