// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>How a choice of variables makes an analysis biased. The page explains the first kind that applies.</summary>
public enum ChoiceFaultKind
{
    /// <summary>The outcome affects the cause.</summary>
    Reversed,

    /// <summary>Something affects both the cause and the outcome, and the analysis ignores it.</summary>
    CommonCause,

    /// <summary>The analysis adjusts for a variable that carries part of the effect, so it removes that part.</summary>
    Mediator,

    /// <summary>The analysis adjusts for something that follows from the outcome.</summary>
    Result,

    /// <summary>The analysis adjusts for something that follows from two others, which connects them.</summary>
    Collider,

    /// <summary>The analysis adjusts for something that follows from a variable that carries part of the effect.</summary>
    MediatorResult,
}
