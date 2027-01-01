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
    /// <summary>The regression in the style of R: "score ~ tutoring + prior grade".</summary>
    public string ToFormula() =>
        $"{GraphText.InSentence(Outcome)} ~ {string.Join(" + ", Adjusted.Prepend(Cause).Select(GraphText.InSentence))}";
}
