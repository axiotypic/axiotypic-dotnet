// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>What a person can select in the graph.</summary>
public enum GraphPart
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>A variable.</summary>
    Variable,

    /// <summary>An arrow of the graph.</summary>
    Arrow,

    /// <summary>An arrow that is not in the graph yet.</summary>
    NewArrow,
}
