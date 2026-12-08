// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// A serializable, contiguous sequence of values of known length and data type.
/// Optionally named, labelled or categorised for use with a <see cref="DataFrame"/>.
/// </summary>
public interface ISeries : IReadOnlySeries
{
    /// <summary>
    /// Gets or sets the optional name of the series.
    /// </summary>
    new string? Name { get; set; }

    /// <summary>
    /// Gets a read-only view of the series.
    /// </summary>
    IReadOnlySeries AsReadOnly();
}
