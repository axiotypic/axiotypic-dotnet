// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements.Numerics;

/// <summary>A selected source row cannot be projected under the requested definition or missing policy.</summary>
public sealed class ProjectionException : ArgumentException
{
    internal ProjectionException(int index, string message, string parameter)
        : base(FormattableString.Invariant($"Source row {index}. {message}"), parameter) => SourceIndex = index;

    /// <summary>The zero-based index before any rows were excluded.</summary>
    public int SourceIndex { get; }
}
