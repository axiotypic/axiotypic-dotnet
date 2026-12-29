// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Log density and energy of a retained state, and diagnostics of the transition that selected it.</summary>
/// <remarks>
/// <c>Energy</c> is the kinetic energy minus the log density. It uses the momentum that the trajectory had at the
/// selected position, and not the momentum that started the trajectory.
/// </remarks>
public readonly record struct NutsDrawDiagnostics(double LogDensity, double Energy, NutsTermination Termination,
    int Depth, int LeapfrogSteps, double MeanAcceptance, double MaximumEnergyIncrease);
