// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Causal;

namespace StudyDesigner.WinUI.Causal;

/// <summary>The form.</summary>
/// <param name="Inputs">The inputs.</param>
/// <param name="Page">The results, which can be a moment older than the inputs, or null before the first ones.</param>
/// <param name="Edit">Changes the inputs.</param>
internal sealed record CausalInputsPanelProps(CausalInputs Inputs, CausalPage? Page, EditInputs Edit);
