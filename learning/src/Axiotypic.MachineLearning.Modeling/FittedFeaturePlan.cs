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

    /// <summary>Gets the fitted branches in predictor order. A design column's zero-based <c>TermId</c>
    /// indexes this list, so several indicators can point to the same branch.</summary>
    public IReadOnlyList<FittedFeature> Features { get; }

    /// <summary>Gets the layout of the encoded columns, including the keys for categorical predictors.</summary>
    /// <remarks>Use <see cref="Transform"/> on raw rows. The schema alone skips filling, scaling,
    /// trimming text and mapping unseen values to a reserved key.</remarks>
    public DesignSchema Schema { get; }

    internal IReadOnlyList<PredictorInput> PredictorInputs => field ??= [.. Features.Select(feature =>
        new PredictorInput(feature.Source.Name, feature.Source.ItemType, PredictorInputRoles.Predictor))];

    /// <summary>Encodes new observations using the rules learned during fitting.</summary>
    /// <param name="data">A nonempty frame with the original predictors in any order. Extra columns are ignored.</param>
    /// <returns>A dense matrix that owns its data, with one row per observation in input order and
    /// <c>Schema.ColumnCount</c> columns. There is no intercept column.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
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

    /// <summary>Writes the same encoded rows as <see cref="Transform"/> into caller-provided storage.</summary>
    /// <param name="data">A nonempty frame with the original predictors in any order.</param>
    /// <param name="destination">A two-dimensional tensor with one row per observation and
    /// <c>Schema.ColumnCount</c> columns. Each indicator needs its own column.</param>
    /// <remarks>The method checks the destination shape before preparing the predictors. It uses temporary
    /// storage for prepared columns, so a preparation failure leaves the destination unchanged.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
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
