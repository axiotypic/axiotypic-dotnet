// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Transforms new frames using the preparation and column layout learned on training rows.</summary>
public sealed class FittedFeaturePlan
{
    internal FittedFeaturePlan(DesignSchema schema, FittedFeature[] features) =>
        (Schema, Features) = (schema, features.ToImmutableArray());

    /// <summary>Gets the fitted branches in input order. A design column's term ID indexes this list.</summary>
    public IReadOnlyList<FittedFeature> Features { get; }

    /// <summary>Gets the encoding of the prepared inputs. Use this plan to transform raw rows.</summary>
    public DesignSchema Schema { get; }

    /// <summary>Returns an owned dense matrix with one row per observation and no intercept column.</summary>
    /// <exception cref="ArgumentException">The frame is empty, a predictor is incompatible or the matrix is too large.</exception>
    /// <exception cref="OverflowException">A standardized result is outside the finite double range.</exception>
    public DesignMatrix Transform(IReadOnlyDataFrame data) => Encode(Index(data), null, default).Matrix;

    internal (DesignMatrix Matrix, double[] Workspace) Encode(FrameColumnIndex data, int[]? sourceRows,
        ReadOnlySpan<double> destination)
    {
        if ((long)data.RowCount * Schema.ColumnCount > Array.MaxLength)
        {
            throw new ArgumentException("The dense matrix is too large. Transform fewer rows at a time.", nameof(data));
        }

        // Create copies the prepared columns into its own storage. The first private column is now free
        // to hold one prediction per row, even when a categorical branch expands to several indicators.
        var values = Prepare(data, sourceRows, destination);
        return (Schema.Create(data.RowCount, values), values[0]);
    }

    /// <summary>Writes to a rows by features matrix. Checks the shape before preparing any values.</summary>
    /// <exception cref="ArgumentException">The frame is empty, a predictor is incompatible, or the destination has
    /// the wrong shape or shares storage between rows or columns.</exception>
    /// <exception cref="OverflowException">A standardized result is outside the finite double range.</exception>
    public void TransformInto(IReadOnlyDataFrame data, TensorSpan<double> destination)
    {
        var frame = Index(data);
        Schema.ValidateDestination(frame.RowCount, destination);
        Schema.Write(Prepare(frame, null, default), destination);
    }

    private static FrameColumnIndex Index(IReadOnlyDataFrame data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var frame = new FrameColumnIndex(data);
        ArgumentOutOfRangeException.ThrowIfZero(frame.RowCount, nameof(data));
        return frame;
    }

    private double[][] Prepare(FrameColumnIndex data, int[]? sourceRows, ReadOnlySpan<double> destination)
    {
        var values = new double[Features.Count][];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = Features[i].Prepare(data, sourceRows, destination);
        }

        return values;
    }
}
