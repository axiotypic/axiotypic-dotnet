// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>A variable in a causal graph.</summary>
/// <param name="Id">Identifies the variable. It stays the same if the name changes.</param>
/// <param name="Name">The name that a person gave it.</param>
/// <param name="IsMeasured">Whether the study can measure it.</param>
/// <param name="X">Where it is, from 0 at the left to 1 at the right.</param>
/// <param name="Y">Where it is, from 0 at the top to 1 at the bottom.</param>
public sealed record GraphVariable(int Id, string Name, bool IsMeasured, double X, double Y);
