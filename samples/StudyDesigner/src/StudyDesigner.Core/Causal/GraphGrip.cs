// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>What is under a pointer.</summary>
/// <param name="Kind">The kind of grip.</param>
/// <param name="From">The variable, or the cause of the arrow.</param>
/// <param name="To">The variable that the arrow affects. For a variable it is the same variable.</param>
public sealed record GraphGrip(GripKind Kind, int From, int To);
