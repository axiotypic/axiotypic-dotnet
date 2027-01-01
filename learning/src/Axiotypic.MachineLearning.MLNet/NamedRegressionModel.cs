// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Collections.Generic;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Keeps the training names of the features with a fitted model, so that a view can be checked against them.</summary>
/// <remarks>
/// A model reads slots by position. Two slots that have changed places keep the vector length, so
/// a length check alone cannot find them. When this model scores a view, the adapter compares the <c>SlotNames</c>
/// annotation of the feature column with <see cref="FeatureNames"/>. It does so before it reads a row.
/// <para>The names must match in the same order under ordinal, case-sensitive comparison. The adapter reports the first
/// difference and never reorders slots. It also refuses a column without names. To score such a column by position,
/// use <see cref="Model"/>.</para>
/// <para><see cref="Predict"/> and <see cref="PredictInto"/> take a matrix, which has no names. They use the columns
/// by position.</para>
/// </remarks>
/// <example>
/// A delivery takes 1 minute, plus 2 per kilometer and 3 per parcel.
/// <code>
/// using System.Numerics.Tensors;
/// using Axiotypic.MachineLearning;
/// using Axiotypic.MachineLearning.MLNet;
///
/// var train = DataViews.FromMatrix(Tensor.Create&lt;double&gt;([0, 0, 1, 0, 0, 1], [3, 2]), [1, 3, 4], ["km", "parcels"]);
/// var model = Regressors.OrdinaryLeastSquares().Fit(train).WithFeatureNames(train);
/// var query = DataViews.FromMatrix(Tensor.Create&lt;double&gt;([5, 2], [1, 2]), featureNames: ["km", "parcels"]);
/// var minutes = model.Predict(query)[0]; // About 17
///
/// var swapped = DataViews.FromMatrix(Tensor.Create&lt;double&gt;([2, 5], [1, 2]), featureNames: ["parcels", "km"]);
/// // model.Predict(swapped) throws ArgumentException. By position alone, it would give about 20.
/// </code>
/// </example>
public sealed class NamedRegressionModel : IRegressionModel
{
    /// <summary>Copies the names and keeps a reference to the model.</summary>
    /// <param name="model">A fitted model. If it is already a <see cref="NamedRegressionModel"/>, its names must equal
    /// <paramref name="featureNames"/>, and the new instance holds the model inside it.</param>
    /// <param name="featureNames">One name per model feature, in training order. Each name must be nonempty and
    /// distinct under ordinal, case-sensitive comparison.</param>
    /// <exception cref="ArgumentNullException"><paramref name="model"/> or <paramref name="featureNames"/> is null.</exception>
    /// <exception cref="ArgumentException">The number of names differs from <see cref="IRegressionModel.FeatureCount"/>,
    /// or a name is null, empty or repeated. Or the model is already bound to other names or another order.</exception>
    public NamedRegressionModel(IRegressionModel model, IEnumerable<string> featureNames)
        : this(model, featureNames, nameof(featureNames))
    {
    }

    internal NamedRegressionModel(IRegressionModel model, IEnumerable<string> featureNames, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(featureNames, parameterName);
        FeatureNames = new ReadOnlyListCollection<string>(featureNames);
        if (FeatureNames.Count != model.FeatureCount)
        {
            throw new ArgumentException($"The model has {model.FeatureCount} features, but there are {FeatureNames.Count} names.",
                parameterName);
        }

        CheckDistinct(FeatureNames, parameterName);

        // The inner model uses positions, so other names here would let a view with swapped slots pass the check.
        if (model is NamedRegressionModel named)
        {
            named.CheckSameNames(FeatureNames, parameterName);
            model = named.Model;
        }

        Model = model;
    }

    /// <summary>Gets the fitted model without the names. Use it to score by position. It is never a
    /// <see cref="NamedRegressionModel"/>.</summary>
    public IRegressionModel Model { get; }

    /// <summary>Gets the feature names in training order.</summary>
    public IReadOnlyList<string> FeatureNames { get; }

    /// <inheritdoc/>
    public bool AcceptsMissingFeatures => Model.AcceptsMissingFeatures;

    /// <inheritdoc/>
    public int FeatureCount => Model.FeatureCount;

    /// <inheritdoc/>
    public double[] Predict(Tensor<double> features) => Model.Predict(features);

    /// <inheritdoc/>
    public void PredictInto(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
        Model.PredictInto(features, destination);

    /// <summary>Reads the names that identify the slots of a checked feature column.</summary>
    internal static string[] ReadNames(DataViewSchema.Column column, string parameterName)
    {
        var names = ReadSlotNames(column, parameterName);
        CheckDistinct(names, parameterName);
        return names;
    }

    /// <summary>Requires the slot names of a column with the width of the model to match the training names.</summary>
    internal void CheckNames(DataViewSchema.Column column, string parameterName)
    {
        var names = ReadSlotNames(column, parameterName);
        for (var slot = 0; slot < names.Length; slot++)
        {
            if (!string.Equals(names[slot], FeatureNames[slot], StringComparison.Ordinal))
            {
                throw new ArgumentException($"Slot {slot} of column '{column.Name}' is named '{names[slot]}', but the model was " +
                    $"trained with '{FeatureNames[slot]}' there. Supply the slots in training order.", parameterName);
            }
        }
    }

    private void CheckSameNames(IReadOnlyList<string> names, string parameterName)
    {
        for (var slot = 0; slot < names.Count; slot++)
        {
            if (!string.Equals(names[slot], FeatureNames[slot], StringComparison.Ordinal))
            {
                throw new ArgumentException($"Feature {slot} is already bound to the name '{FeatureNames[slot]}', and not " +
                    $"'{names[slot]}'. Use the names from training, in the same order.", parameterName);
            }
        }
    }

    private static string[] ReadSlotNames(DataViewSchema.Column column, string parameterName)
    {
        VBuffer<ReadOnlyMemory<char>> names = default;
        if (column.HasSlotNames())
        {
            column.GetSlotNames(ref names);
        }

        var width = ((VectorDataViewType)column.Type).Size;
        return names.Length == width
            ? [.. names.DenseValues().Select(name => name.ToString())]
            : throw new ArgumentException($"Column '{column.Name}' does not name its {width} slots. To use the slots by position, " +
                "use the model without feature names.", parameterName);
    }

    private static void CheckDistinct(IReadOnlyList<string> names, string parameterName)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var slot = 0; slot < names.Count; slot++)
        {
            if (string.IsNullOrEmpty(names[slot]))
            {
                throw new ArgumentException($"Feature {slot} has no name.", parameterName);
            }

            if (!seen.Add(names[slot]))
            {
                throw new ArgumentException($"Two features have the name '{names[slot]}', so a name cannot identify each one.",
                    parameterName);
            }
        }
    }
}
