// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>
/// A serializable, contiguous sequence of values of known length and data type.
/// Optionally named, labeled or categorized for use with a <see cref="DataFrame"/>.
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
