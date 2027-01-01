// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Causal;

namespace StudyDesigner.WinUI.Causal;

/// <summary>The details of what is selected.</summary>
/// <param name="Graph">The graph.</param>
/// <param name="Selection">What is selected.</param>
/// <param name="Select">Selects something else.</param>
/// <param name="Edit">Changes the inputs.</param>
/// <param name="Finish">Ends an action with many small edits.</param>
/// <param name="Cancel">Takes back an action with many small edits that has not ended.</param>
/// <param name="Leave">Gives the keyboard to the graph, before the button that has it goes away.</param>
internal sealed record GraphDetailsPanelProps(
    CausalGraph Graph, GraphSelection Selection, Action<GraphSelection> Select, EditInputs Edit, Action Finish,
    Action<string> Cancel, Action Leave);
