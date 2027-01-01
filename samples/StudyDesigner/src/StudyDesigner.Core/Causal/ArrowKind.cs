// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>What an arrow does for the question. The same thing has the same color in the graph and in the tiles.</summary>
public enum ArrowKind
{
    /// <summary>Neither of the others.</summary>
    Other,

    /// <summary>It carries part of the effect that the question is about.</summary>
    Effect,

    /// <summary>It is on a path that adds bias.</summary>
    Bias,

    /// <summary>It is part of a loop that a new arrow would close.</summary>
    Loop,
}
