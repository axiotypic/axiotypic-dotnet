// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Plot;

/// <summary>The way that a diagram runs from causes to effects.</summary>
public enum DiagramDirection
{
    /// <summary>Every cause is above its effects.</summary>
    TopToBottom,

    /// <summary>Every cause is to the left of its effects.</summary>
    LeftToRight,
}
