// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>Identifies a fault in a graph declaration.</summary>
public enum DagFaultCode
{
    /// <summary>The variable ID is empty or contains only white space.</summary>
    EmptyId,

    /// <summary>Another declaration has the same ID.</summary>
    DuplicateId,

    /// <summary>An endpoint belongs to another builder or was discarded.</summary>
    ForeignHandle,

    /// <summary>An arrow points from a variable to itself.</summary>
    SelfLoop,

    /// <summary>The same arrow was declared more than once.</summary>
    DuplicateArrow,

    /// <summary>The arrows form a directed cycle.</summary>
    Cycle,

    /// <summary>An arrow points from a later measurement to an earlier one.</summary>
    TimeOrder,
}
