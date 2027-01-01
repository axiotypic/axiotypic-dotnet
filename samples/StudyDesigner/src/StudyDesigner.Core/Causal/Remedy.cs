// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>A change to a study after which a choice of variables answers the question.</summary>
/// <param name="Measured">The variable to measure, or null to measure all of them or to choose the cause at random.</param>
/// <param name="IsRandom">Whether chance decides the cause.</param>
/// <param name="Inputs">The changed study with its best choice of variables.</param>
/// <param name="Choice">What that choice finds.</param>
public sealed record Remedy(int? Measured, bool IsRandom, CausalInputs Inputs, Choice Choice);
