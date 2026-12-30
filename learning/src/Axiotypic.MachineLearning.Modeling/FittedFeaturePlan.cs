// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Transforms new frames using the preparation and column layout learned on training rows.</summary>
/// <remarks>
/// Call <see cref="Transform"/> to get a new matrix or <see cref="TransformInto"/> to reuse storage.
/// Both look up predictors by name and preserve row order. The plan fixes the order of the output
/// columns, even if a new frame lists its predictors in a different order.
/// </remarks>
/// <example>
/// Trace an indicator back to its original input. The site produces two columns, so the
/// third design column comes from the second predictor. Indices start at zero.
/// <code language="csharp">
/// using Axiotypic.DataFrames;
/// using Axiotypic.MachineLearning.Modeling;
/// using Axiotypic.Statistics;
///
/// ReadOnlyDataFrame data =
/// [
///     ReadOnlySeries.Create([2d, 4], "hours"),
///     ReadOnlySeries.Create(["A", "C"], "site")
/// ];
/// var encoder = Features.Combine(
///     Col.Named&lt;double&gt;("hours").ImputeMean(),
///     Col.Named&lt;string&gt;("site").Trim().Treatment("A", ["A", "B", "C"])).Fit(data);
///
/// var column = encoder.Schema.Columns[2];
/// string label = column.DisplayName; // site[C]
/// string source = encoder.Features[column.TermId].Source.Name; // site
/// double indicator = encoder.Transform(data)[1, 2]; // 1
/// </code>
/// </example>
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
    /// storage for prepared columns, so a preparation failure leaves the destination unchanged. For
    /// two observations and three encoded columns, use a tensor of shape <c>[2, 3]</c>. Its six
    /// positions must refer to separate elements. Row-major and column-major storage both work.</remarks>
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
