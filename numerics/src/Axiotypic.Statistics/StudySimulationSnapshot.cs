// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>How many studies of a simulation have finished, over all sizes and workers.</summary>
/// <param name="Completed">The number of studies with a result.</param>
/// <param name="Failed">The number of studies that threw an exception.</param>
/// <param name="Scheduled">The number of studies to run, or null before the simulation starts.</param>
public readonly record struct StudySimulationSnapshot(int Completed, int Failed, int? Scheduled);
