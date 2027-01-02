// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Causal;

namespace StudyDesigner.WinUI.Causal;

/// <summary>The results below the graph.</summary>
/// <param name="Page">What the results say.</param>
/// <param name="Palette">The colors.</param>
/// <param name="Width">The space for the results.</param>
/// <param name="Apply">Makes a change that the page suggests.</param>
/// <param name="Plan">Opens the study on the power page, or null if its analysis is not valid.</param>
internal sealed record CausalResultsPanelProps(
    CausalPage Page, GraphPalette Palette, double Width, Action<Suggestion> Apply, Action? Plan);
