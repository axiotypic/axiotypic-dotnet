// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>A variable that the analysis could adjust for.</summary>
/// <param name="Variable">The variable.</param>
/// <param name="Caption">What adjusting for it does.</param>
/// <param name="IsAdjusted">Whether the analysis adjusts for it.</param>
public sealed record CandidateRow(GraphVariable Variable, string Caption, bool IsAdjusted);
