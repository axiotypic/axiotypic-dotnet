// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Regression;

/// <summary>What <see cref="WaldLogit"/> did with one study.</summary>
public sealed class WaldLogitResult
{
    internal WaldLogitResult(MethodOutcome outcome, RecordedFit<BinomialFit>? fit) => (Outcome, Fit) = (outcome, fit);

    /// <summary>Gets the outcome to give to <see cref="AnalysisRun.Record"/>.</summary>
    /// <remarks>
    /// Each effect has the detail <c>standardError</c>. If the fit was tried, the outcome has the details <c>iterations</c> and
    /// <c>fitStatus</c>, which is the name of a <see cref="FitStatus"/>.
    /// </remarks>
    public MethodOutcome Outcome { get; }

    /// <summary>Gets the fit or its rejection, or null if nothing was fitted or the caller stopped the fit.</summary>
    /// <remarks>A saved run does not hold it.</remarks>
    public RecordedFit<BinomialFit>? Fit { get; }
}
