// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>A variable at the other end of an arrow.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Effect">The effect of the arrow, in standard deviations.</param>
public sealed record ListedEffect(string Name, string Effect);
