// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.CommandLine;

/// <summary>One count for a <see cref="ProgressDisplay"/> to show.</summary>
/// <param name="Name">The name of the work, such as a chain or a set of replicates.</param>
/// <param name="Completed">How many have finished.</param>
/// <param name="Total">How many there are, or <see langword="null"/> if that is not known.</param>
public readonly record struct ProgressStep(string Name, long Completed, long? Total = null);
