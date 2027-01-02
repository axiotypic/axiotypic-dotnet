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
/// columns, even if a new frame lists its predictors in a different order. Read their names from
/// <see cref="Columns"/>.
/// </remarks>
/// <example>
/// Trace an indicator back to its original input. The site produces two columns, so the
/// third design column comes from the second predictor. Indices start at zero. The indicator
/// compares site C with the reference level, site A.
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
/// var column = encoder.Columns[2];
/// string label = column.DisplayName; // site[C]
/// var site = (FittedTreatmentFeature)encoder.Features[column.TermId];
/// string source = site.Source.Name; // site
/// string reference = site.ReferenceLevel; // A
/// double indicator = encoder.Transform(data)[1, 2]; // 1
/// </code>
/// <code language="fsharp">
/// open Axiotypic.DataFrames
/// open Axiotypic.MachineLearning.Modeling
/// open Axiotypic.Statistics
///
/// let data =
///     ReadOnlyDataFrame.Create(
///         ReadOnlySeries.Create([| 2.; 4. |], "hours"),
///         ReadOnlySeries.Create([| "A"; "C" |], "site")
///     )
///
/// let encoder =
///     Features.Combine(
///         Col.Named&lt;float&gt;("hours").ImputeMean(),
///         Col.Named&lt;string&gt;("site").Trim().Treatment("A", [| "A"; "B"; "C" |])
///     ).Fit(data)
///
/// let column = encoder.Columns[2]
/// let label = column.DisplayName // site[C]
/// let site = encoder.Features[column.TermId] :?> FittedTreatmentFeature
/// let source = site.Source.Name // site
/// let reference = site.ReferenceLevel // A
/// let indicator = encoder.Transform(data)[1, 2] // 1.
/// </code>
/// </example>
public sealed class FittedFeaturePlan
{
    internal FittedFeaturePlan(DesignSchema schema, FittedFeature[] features) =>
        (Schema, Features) = (schema, features.ToImmutableArray());

    /// <summary>Gets the fitted branches in predictor order. A design column's zero-based <c>TermId</c>
    /// indexes this list, so several indicators can point to the same branch.</summary>
    public IReadOnlyList<FittedFeature> Features { get; }

    /// <summary>Gets the columns that <see cref="Transform"/> returns, in the order of a fitted model's slopes.</summary>
    /// <remarks>
    /// Each <see cref="DesignColumn.DisplayName"/> names the predictor, and the level for an indicator.
    /// <see cref="DesignColumn.Index"/> is the position in a row of the matrix. Ridge and binary logistic
    /// regression have one slope for each column, at <c>Slopes[column.Index]</c>. Multinomial logistic regression
    /// has one row of slopes for each class, so the slope for class <c>k</c> is <c>Slopes[k, column.Index]</c>.
    /// There is no intercept column, so a model keeps its intercepts separately. The list is read-only and holds
    /// the same columns as <see cref="Schema"/>.
    /// </remarks>
    public IReadOnlyList<DesignColumn> Columns => Schema.Columns;

    /// <summary>Gets the layout of the encoded columns, including the keys for categorical predictors.</summary>
    /// <remarks>
    /// The schema describes values that are already prepared. Pass raw rows to <see cref="Transform"/> of this
    /// encoder, not to <see cref="DesignSchema.Transform(IReadOnlyDataFrame)"/>. The schema alone skips filling,
    /// scaling, trimming text and mapping unseen values to a reserved key, and it can return wrong numbers
    /// without an error. After standardizing the training values 0 and 2, a raw value of 3 becomes 2 through the
    /// encoder and stays 3 through the schema. For the column names alone, use <see cref="Columns"/>.
    /// </remarks>
    public DesignSchema Schema { get; }

    internal IReadOnlyList<PredictorInput> PredictorInputs => field ??= [.. Features.Select(feature =>
        new PredictorInput(feature.Source.Name, feature.Source.ItemType, PredictorInputRoles.Predictor))];

    /// <summary>Encodes raw observations using the rules learned during fitting.</summary>
    /// <param name="data">A nonempty frame with the original predictors in any order. Extra columns are ignored.</param>
    /// <returns>A dense matrix that owns its data, with one row per observation in input order and
    /// one column for each of <see cref="Columns"/>. There is no intercept column.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException">The frame is empty, a predictor is incompatible or the matrix is too large.</exception>
    /// <exception cref="OverflowException">A scaled result is outside the finite double range.</exception>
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
    /// one column for each of <see cref="Columns"/>. Each indicator needs its own column.</param>
    /// <remarks>The method checks the destination shape before preparing the predictors. It uses temporary
    /// storage for prepared columns, so a preparation failure leaves the destination unchanged. For
    /// two observations and three encoded columns, use a tensor of shape <c>[2, 3]</c>. Its six
    /// positions must refer to separate elements. Row-major and column-major storage both work.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException">The frame is empty, a predictor is incompatible, or the destination has
    /// the wrong shape or shares storage between rows or columns.</exception>
    /// <exception cref="OverflowException">A scaled result is outside the finite double range.</exception>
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
