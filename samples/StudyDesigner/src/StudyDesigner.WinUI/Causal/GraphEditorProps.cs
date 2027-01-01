// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.UI.Reactor.Input;
using StudyDesigner.Core.Causal;

namespace StudyDesigner.WinUI.Causal;

/// <summary>The drawing of the graph.</summary>
/// <param name="Inputs">The inputs.</param>
/// <param name="Analysis">The results, which color the arrows, or null if there are none.</param>
/// <param name="Palette">The colors.</param>
/// <param name="Width">The space for the drawing.</param>
/// <param name="Selection">What is selected.</param>
/// <param name="Select">Selects something else.</param>
/// <param name="Edit">Changes the inputs.</param>
/// <param name="Card">The card, whose buttons and details also change the graph.</param>
/// <param name="Graph">The drawing, which has the keyboard when nothing in it does.</param>
internal sealed record GraphEditorProps(
    CausalInputs Inputs, CausalAnalysis? Analysis, GraphPalette Palette, double Width, GraphSelection Selection,
    Action<GraphSelection> Select, EditInputs Edit, ElementRef Card, ElementRef Graph);
