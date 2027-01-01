// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>The inputs that the tests start from.</summary>
internal static class Examples
{
    /// <summary>A gain of about 5 points, and a t test that can claim only gains.</summary>
    public static StudyInputs Plan { get; } = new() { Gain = 5 };

    /// <summary>The same study with a Bayesian analysis.</summary>
    public static StudyInputs Simulation { get; } = Plan with { Analysis = AnalysisKind.PosteriorProbability };
}
