// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>Says which simulated study an analysis works on.</summary>
/// <param name="Size">The size of the study, such as the number of people in each group.</param>
/// <param name="Index">The number of the study among those of its size, from zero.</param>
/// <param name="AnalysisSeed">
/// A seed for the random numbers of the analysis, such as those of a Bayesian sampler or a bootstrap. It depends on the seed
/// of the simulation, the size and the number of the study.
/// </param>
public readonly record struct StudyReplicate(int Size, int Index, ulong AnalysisSeed);
