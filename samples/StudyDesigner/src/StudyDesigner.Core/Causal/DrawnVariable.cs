// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>A variable in the drawing.</summary>
/// <param name="Variable">The variable.</param>
/// <param name="X">The middle of its box, from the left.</param>
/// <param name="Y">The middle of its box, from the top.</param>
/// <param name="Role">What it is for the analysis, or an empty text.</param>
/// <param name="IsAdjusted">Whether the analysis adjusts for it. It then has a second outline.</param>
public sealed record DrawnVariable(GraphVariable Variable, double X, double Y, string Role, bool IsAdjusted);
