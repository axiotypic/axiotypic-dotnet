// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>An arrow in a causal graph: one variable affects another.</summary>
/// <param name="From">The cause.</param>
/// <param name="To">What it affects.</param>
/// <param name="Effect">
/// How many standard deviations <paramref name="To"/> changes if <paramref name="From"/> is one standard deviation higher and
/// every other cause stays the same.
/// </param>
public sealed record GraphArrow(int From, int To, double Effect);
