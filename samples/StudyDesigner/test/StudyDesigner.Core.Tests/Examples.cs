// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core;

/// <summary>The inputs that the tests start from.</summary>
internal static class Examples
{
    /// <summary>A gain of about 5 points, and a t test that can claim only gains.</summary>
    public static StudyExample Plan { get; } = new() { Gain = 5 };

    /// <summary>
    /// The regression of the example on the causal graph page. NumPy gives the spread. One standard deviation more tutoring adds
    /// about 2 points.
    /// </summary>
    public static StudyExample Regression { get; } = new()
    {
        Design = StudyDesign.Regression,
        Regression = new("Tutoring", "Score", ["Prior grade", "Exam version"], 0.7969435661444589),
        Gain = 2,
        GainStandardDeviation = 1,
        Size = 150,
    };

    /// <summary>The first study with a Bayesian analysis.</summary>
    public static StudyExample Simulation { get; } = Plan with { Analysis = AnalysisKind.PosteriorProbability };
}
