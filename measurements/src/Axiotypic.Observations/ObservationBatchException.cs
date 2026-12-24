// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Measurements;

namespace Axiotypic.Observations;

/// <summary>A null or incompatible observation encountered while creating a batch.</summary>
public sealed class ObservationBatchException : ArgumentException
{
    internal ObservationBatchException(int index, string message, CompatibilityReport? report = null)
        : base(FormattableString.Invariant($"Row {index}. {message}"), "rows")
    {
        Index = index;
        Report = report;
    }

    /// <summary>The zero-based index of the first failing row.</summary>
    public int Index { get; }

    /// <summary>Representation differences for conflicting definitions with the same ID.</summary>
    /// <remarks>Category positions are those in the definition of the batch.</remarks>
    public CompatibilityReport? Report { get; }
}
