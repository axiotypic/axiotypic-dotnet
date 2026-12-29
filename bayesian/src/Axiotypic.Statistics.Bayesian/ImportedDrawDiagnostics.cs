// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What NetMC did to make one draw of the original fit.</summary>
/// <param name="LogDensity">The log density at the draw, up to a constant.</param>
/// <param name="MeanAcceptance">The mean acceptance probability along the trajectory.</param>
/// <param name="StepSize">The step size of the trajectory.</param>
/// <param name="Depth">The number of times the trajectory doubled.</param>
/// <param name="LeapfrogSteps">The number of leapfrog steps.</param>
/// <param name="Diverged">Whether the trajectory diverged.</param>
public readonly record struct ImportedDrawDiagnostics(double LogDensity, double MeanAcceptance, double StepSize, int Depth,
    int LeapfrogSteps, bool Diverged);
