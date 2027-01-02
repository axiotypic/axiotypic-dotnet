// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>What a person takes hold of when they press the graph.</summary>
public enum GripKind
{
    /// <summary>A variable, to move it.</summary>
    Variable,

    /// <summary>The edge of a variable, to draw an arrow from it.</summary>
    Edge,

    /// <summary>An arrow, to select it.</summary>
    Arrow,

    /// <summary>The start of the selected arrow, to give it another cause.</summary>
    ArrowStart,

    /// <summary>The end of the selected arrow, to let it affect another variable.</summary>
    ArrowEnd,
}
