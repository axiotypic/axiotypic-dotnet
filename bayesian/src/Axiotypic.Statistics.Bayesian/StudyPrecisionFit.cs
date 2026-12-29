// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The outcome and, when available, the joint draws and simulation precision of one study.</summary>
public sealed class StudyPrecisionFit
{
    internal StudyPrecisionFit(MethodOutcome outcome, Posterior? draws = null, StudyPrecision? precision = null) =>
        (Outcome, Draws, Precision) = (outcome, draws, precision);

    /// <summary>Gets the outcome to record in the study, including a blocked, canceled or failed attempt.</summary>
    public MethodOutcome Outcome { get; }

    /// <summary>Gets the posterior to save separately, or null if the fit did not succeed.</summary>
    public Posterior? Draws { get; }

    /// <summary>Gets the precision of this fit, or null if the fit did not succeed.</summary>
    public StudyPrecision? Precision { get; }
}
