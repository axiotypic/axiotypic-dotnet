// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.Learning.MLNet;

/// <summary>Converts between ML.NET views and the arrays that Axiotypic regression uses.</summary>
public static class DataViews
{
    /// <summary>Makes a view with a <c>Features</c> column of Double vectors and, if there are labels, a <c>Label</c>
    /// column of Single numbers.</summary>
    /// <remarks>The view owns a copy of its data. A label is Single because the ML.NET evaluators need that type, so it
    /// can round.</remarks>
    /// <param name="features">One row per observation.</param>
    /// <param name="labels">One label per row, or null.</param>
    /// <param name="featureNames">One name per feature, which become the slot names of the column, or null.</param>
    /// <exception cref="ArgumentException">The lengths differ.</exception>
    /// <exception cref="OverflowException">A label is outside the range of Single.</exception>
    public static IDataView FromMatrix(Tensor<double> features, double[]? labels = null, string[]? featureNames = null)
    {
        ArgumentNullException.ThrowIfNull(features);
        if (features.Rank != 2 || features.Lengths[1] == 0)
        {
            throw new ArgumentException("Expected a matrix with at least one feature.", nameof(features));
        }

        var (rows, width) = (checked((int)features.Lengths[0]), checked((int)features.Lengths[1]));
        if (labels is not null && labels.Length != rows)
        {
            throw new ArgumentException("Supply one label per row.", nameof(labels));
        }

        if (featureNames is not null && featureNames.Length != width)
        {
            throw new ArgumentException("Supply one name per feature.", nameof(featureNames));
        }

        var values = new double[checked(rows * width)];
        features.FlattenTo(values);
        var annotations = new DataViewSchema.Annotations.Builder();
        if (featureNames is not null)
        {
            AddNames(annotations, "SlotNames", featureNames);
        }

        List<ArrayColumn> columns =
        [
            ArrayColumn.Create("Features", new VectorDataViewType(NumberDataViewType.Double, width),
                (int row, ref VBuffer<double> value) => Copy(values.AsSpan(row * width, width), ref value),
                annotations.ToAnnotations()),
        ];
        if (labels is not null)
        {
            var narrow = Array.ConvertAll(labels, ToSingle);
            columns.Add(ArrayColumn.Create("Label", NumberDataViewType.Single,
                (int row, ref float value) => value = narrow[row]));
        }

        return new ArrayDataView(rows, columns);
    }

    /// <summary>Fits a regressor to a view.</summary>
    /// <remarks>This reads the view once, and holds all of its rows in memory for the fit.</remarks>
    /// <param name="regressor">The estimator, such as a pipeline.</param>
    /// <param name="view">The training rows.</param>
    /// <param name="features">A column of Single or Double vectors with a fixed length.</param>
    /// <param name="label">A column of Single or Double numbers.</param>
    /// <param name="cancellationToken">Stops the read and the fit.</param>
    public static TModel Fit<TModel>(this IRegressor<TModel> regressor, IDataView view, string features = "Features",
        string label = "Label", CancellationToken cancellationToken = default) where TModel : IRegressionModel
    {
        ArgumentNullException.ThrowIfNull(regressor);
        ArgumentNullException.ThrowIfNull(label);
        using var reader = new DataViewBatchReader(view, features, label, cancellationToken: cancellationToken);
        var values = new List<double>();
        var labels = new List<double>();
        while (reader.Read())
        {
            var start = values.Count;
            CollectionsMarshal.SetCount(values, checked(start + reader.RowCount * reader.FeatureCount));
            reader.Features.FlattenTo(CollectionsMarshal.AsSpan(values)[start..]);
            labels.AddRange(reader.Labels);
        }

        return regressor.Fit(Tensor.Create(values.ToArray(), [labels.Count, reader.FeatureCount]), [.. labels],
            cancellationToken: cancellationToken);
    }

    /// <summary>Predicts every row of a view, one batch at a time, without narrowing the predictions.</summary>
    /// <param name="model">The fitted model.</param>
    /// <param name="view">The rows to score.</param>
    /// <param name="features">A column of Single or Double vectors with the width of the model.</param>
    /// <param name="batchRows">The largest number of rows to hold at once.</param>
    /// <param name="cancellationToken">Checked before each row.</param>
    public static double[] Predict(this IRegressionModel model, IDataView view, string features = "Features",
        int batchRows = DataViewBatchReader.DefaultBatchRows, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        using var reader = new DataViewBatchReader(view, features, batchRows: batchRows,
            cancellationToken: cancellationToken);
        CheckWidth(model, reader.FeatureCount, features);
        var scores = new List<double>();
        while (reader.Read())
        {
            var start = scores.Count;
            CollectionsMarshal.SetCount(scores, checked(start + reader.RowCount));
            model.PredictInto(reader.Features, CollectionsMarshal.AsSpan(scores)[start..]);
        }

        return [.. scores];
    }

    internal static void CheckWidth(IRegressionModel model, int width, string features)
    {
        if (model.FeatureCount != width)
        {
            throw new ArgumentException($"The model has {model.FeatureCount} features, but column '{features}' has {width}.",
                nameof(features));
        }
    }

    /// <summary>Rounds to Single. Refuses a finite number that would become infinite.</summary>
    internal static float ToSingle(double value)
    {
        var narrow = (float)value;
        return float.IsFinite(narrow) || !double.IsFinite(value)
            ? narrow
            : throw new OverflowException("A value is outside the range of Single.");
    }

    internal static void AddNames(DataViewSchema.Annotations.Builder annotations, string kind, IReadOnlyList<string> names)
    {
        var text = new ReadOnlyMemory<char>[names.Count];
        for (var i = 0; i < text.Length; i++)
        {
            text[i] = names[i].AsMemory();
        }

        annotations.Add(kind, new VectorDataViewType(TextDataViewType.Instance, text.Length),
            (ref VBuffer<ReadOnlyMemory<char>> value) => Copy<ReadOnlyMemory<char>>(text, ref value));
    }

    // The caller owns the buffer and can change it, so never hand out an array of ours.
    private static void Copy<T>(ReadOnlySpan<T> source, ref VBuffer<T> destination)
    {
        var editor = VBufferEditor.Create(ref destination, source.Length);
        source.CopyTo(editor.Values);
        destination = editor.Commit();
    }
}
