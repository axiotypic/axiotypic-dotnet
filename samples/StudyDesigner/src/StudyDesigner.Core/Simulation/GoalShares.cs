// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Simulation;

/// <summary>How often the simulated studies of one size and one truth reach each goal.</summary>
/// <param name="Claims">The share that claims a gain.</param>
/// <param name="Narrow">The share with a narrow interval.</param>
/// <param name="NarrowClaims">The share that claims a gain and has a narrow interval.</param>
/// <param name="Success">The share that claims a gain that is there.</param>
internal sealed record GoalShares(
    SimulatedShare Claims, SimulatedShare Narrow, SimulatedShare NarrowClaims, SimulatedShare Success);
