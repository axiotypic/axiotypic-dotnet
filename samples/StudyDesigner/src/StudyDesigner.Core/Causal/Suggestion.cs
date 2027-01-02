// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>A change that a person can make with one click.</summary>
/// <param name="Text">What the button says.</param>
/// <param name="Inputs">The inputs after the change.</param>
public sealed record Suggestion(string Text, CausalInputs Inputs);
