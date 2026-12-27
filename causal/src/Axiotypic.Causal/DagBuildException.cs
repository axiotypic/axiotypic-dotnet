// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>The declarations in a <see cref="DagBuilder"/> do not describe a valid graph.</summary>
public sealed class DagBuildException : InvalidOperationException
{
    internal DagBuildException(IReadOnlyList<DagFault> faults)
        : base($"Cannot build the graph. Faults include {string.Join(", ", faults.Select(fault => fault.Code))}.")
    {
        Faults = faults;
    }

    /// <summary>Gets the read-only list of all faults found in this build.</summary>
    public IReadOnlyList<DagFault> Faults { get; }
}
