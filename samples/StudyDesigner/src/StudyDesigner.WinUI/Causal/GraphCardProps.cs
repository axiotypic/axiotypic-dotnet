// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Causal;

namespace StudyDesigner.WinUI.Causal;

/// <summary>The graph with its buttons and details.</summary>
/// <param name="History">The inputs and the edits.</param>
/// <param name="Analysis">The results, which can be a moment older than the inputs, or null if there are none.</param>
/// <param name="Palette">The colors.</param>
/// <param name="Width">The space for the card.</param>
/// <param name="IsActive">Whether the page is in front. Another page must not take its keyboard shortcuts.</param>
/// <param name="Edit">Changes the inputs.</param>
/// <param name="Update">Changes the history, to undo and to end an action.</param>
internal sealed record GraphCardProps(
    EditHistory<CausalInputs> History, CausalAnalysis? Analysis, GraphPalette Palette, double Width, bool IsActive, EditInputs Edit,
    Action<Func<EditHistory<CausalInputs>, EditHistory<CausalInputs>>> Update);
