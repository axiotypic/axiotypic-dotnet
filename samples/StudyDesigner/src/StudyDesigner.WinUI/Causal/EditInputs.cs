// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Causal;

namespace StudyDesigner.WinUI.Causal;

/// <summary>Changes the inputs of the causal graph page, and remembers how to undo that.</summary>
/// <param name="change">The change.</param>
/// <param name="action">Names an action with many small edits, which are undone together.</param>
internal delegate void EditInputs(Func<CausalInputs, CausalInputs> change, string? action = null);
