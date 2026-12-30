// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Causal.Plot;

/// <summary>The labels that the caller chose, and the width at which to break them.</summary>
internal sealed record DiagramLabels
{
    internal ImmutableDictionary<DagVariable, string> Names { get; init; } = ImmutableDictionary<DagVariable, string>.Empty;
    internal double MaximumWidth { get; init; } = double.PositiveInfinity;
}
