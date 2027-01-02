// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using StudyDesigner.Core.Causal;

namespace StudyDesigner.WinUI.Causal;

/// <summary>The causal graph page.</summary>
/// <param name="IsActive">Whether the page is in front.</param>
/// <param name="Plan">Opens a valid analysis on the power page.</param>
internal sealed record CausalGraphPageProps(bool IsActive, Action<CausalPage> Plan);
