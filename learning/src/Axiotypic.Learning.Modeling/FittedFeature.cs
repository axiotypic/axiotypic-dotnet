// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Learning.Modeling;

/// <summary>The preparation learned for one source column.</summary>
public abstract class FittedFeature
{
    internal FittedFeature(ColumnRef source) => Source = source;

    /// <summary>Gets the original column requirement.</summary>
    public ColumnRef Source { get; }

    // The schema consumes numeric values and zero-based level positions, one array per predictor.
    internal abstract double[] Prepare(FrameColumnIndex frame, int[]? sourceRows, ReadOnlySpan<double> destination);
}
