// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Causal;

namespace StudyDesigner.WinUI.Causal;

/// <summary>A box for the name of a variable.</summary>
/// <param name="Graph">The graph, which says whether a name is allowed.</param>
/// <param name="Variable">The variable.</param>
/// <param name="Rename">Gives the variable a name that is allowed.</param>
/// <param name="Finish">Tells that the person is done.</param>
/// <param name="Cancel">Goes back to the name from before the typing.</param>
internal sealed record NameBoxProps(
    CausalGraph Graph, GraphVariable Variable, Action<string> Rename, Action Finish, Action Cancel);
