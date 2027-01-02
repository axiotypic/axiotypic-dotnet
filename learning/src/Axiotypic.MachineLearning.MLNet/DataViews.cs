// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Builds ML.NET data views from matrices and fits or runs Axiotypic regression models on views.</summary>
/// <remarks>
/// An <see cref="IDataView"/> describes a table through its schema and supplies rows through a cursor.
/// The adapter reads each feature vector in slot order. A slot is one position in that vector.
/// Use the same order and units for training and prediction. A model uses the slots by position, and the adapter
/// ignores their names unless you bind the model to them with <see cref="WithFeatureNames"/>.
/// <para>Import <c>Axiotypic.MachineLearning.MLNet</c> to call <see cref="Fit{TModel}"/>, <see cref="Predict"/>,
/// <see cref="WithFeatureNames"/> and <see cref="WithSingleLabel"/> as extension methods.</para>
/// </remarks>
public static class DataViews
{
    /// <summary>Copies a matrix into an ML.NET view, optionally with one regression target per row.</summary>
    /// <param name="features">A two-dimensional tensor with one row per observation and at least one column.
    /// Each column becomes one slot in the <c>Features</c> vector.</param>
    /// <param name="labels">One target per row, or null to omit the <c>Label</c> column.</param>
    /// <param name="featureNames">One name per feature in column order, or null to omit the <c>SlotNames</c>
    /// annotation. Naming a slot does not create another column.</param>
    /// <returns>A view in matrix row order with fixed-length <see cref="double"/> vectors and, if supplied,
    /// scalar <see cref="double"/> labels. Later changes to the inputs leave the view unchanged.</returns>
    /// <remarks>
    /// The view keeps every feature and label without rounding, so a fit to it uses the same numbers as a fit to
    /// the matrix and the array. ML.NET's own regression trainers and evaluator need single-precision labels.
    /// Add them with <see cref="WithSingleLabel"/>.
    /// <para>The view can contain NaN or infinity. The adapter rejects these values when it reads the
    /// affected features or labels for regression.</para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="features"/> is null.</exception>
    /// <exception cref="ArgumentException">The input is not a matrix, has no columns or has the wrong number
    /// of labels or slot names.</exception>
    /// <exception cref="OverflowException">A dimension or the element count exceeds <see cref="int.MaxValue"/>.</exception>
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
            double[] targets = [.. labels];
            columns.Add(ArrayColumn.Create("Label", NumberDataViewType.Double,
                (int row, ref double value) => value = targets[row]));
        }

        return new ArrayDataView(rows, columns);
    }

    /// <summary>Adds a single-precision copy of a label, which ML.NET needs to evaluate a regression.</summary>
    /// <param name="view">A view with the label. It can already hold scores.</param>
    /// <param name="label">Name of a scalar Single or Double column.</param>
    /// <param name="output">Name of the new Single column. If the view has a column with this name, the new column
    /// takes the name in lookups.</param>
    /// <returns>The input view with the new column after its own. The original label keeps its type and values.</returns>
    /// <remarks>
    /// The conversion rounds to the nearest <see cref="float"/>, which holds about seven significant decimal digits.
    /// For example, 16,777,217 becomes 16,777,216. Train on the original column, and give only the evaluator
    /// the new one. To evaluate without rounding, use <see cref="Metrics"/> with the original targets and the results
    /// of <see cref="Predict"/>.
    /// <para>The conversion happens when a cursor reads the column. That read throws <see cref="OverflowException"/>
    /// if a finite label would become infinite. NaN and infinity stay as they are.</para>
    /// </remarks>
    /// <example>
    /// The model predicts 16,777,216, which is one less than the target. The evaluator cannot see the difference.
    /// <code>
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.MLNet;
    /// using Microsoft.ML;
    ///
    /// var x = Tensor.Create&lt;double&gt;([1], [1, 1]);
    /// var model = Regressors.Mean().Fit(DataViews.FromMatrix(x, [16_777_216]));
    /// var test = DataViews.FromMatrix(x, [16_777_217]);
    /// var scored = new ScoredDataView(test, model).WithSingleLabel();
    /// var rounded = new MLContext().Regression.Evaluate(scored, labelColumnName: "SingleLabel").MeanAbsoluteError; // 0
    /// var exact = Metrics.MeanAbsoluteError([16_777_217], model.Predict(test)); // 1
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The view or a column name is null.</exception>
    /// <exception cref="ArgumentException">The label column is missing, has the wrong type or holds keys, or
    /// <paramref name="output"/> is empty.</exception>
    public static IDataView WithSingleLabel(this IDataView view, string label = "Label", string output = "SingleLabel")
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentException.ThrowIfNullOrEmpty(output);
        var column = Columns.Find(view.Schema, label);
        Columns.CheckNumber(column, nameof(label));
        return new SingleLabelView(view, column, output);
    }

    /// <summary>Binds a fitted model to the slot names of its training view.</summary>
    /// <param name="model">A model fitted to <paramref name="view"/>.</param>
    /// <param name="view">The training view. Only its schema is read.</param>
    /// <param name="features">Name of the feature column used for training.</param>
    /// <returns>The model with its feature names. Before it scores a view, the adapter requires the same slot names in
    /// the same order.</returns>
    /// <remarks>If you load a model without its training view, give the names to the constructor of
    /// <see cref="NamedRegressionModel"/>.</remarks>
    /// <exception cref="ArgumentNullException">The model, view or column name is null.</exception>
    /// <exception cref="ArgumentException">The feature column is missing, has the wrong type or has a different width
    /// from the model. Or it has no slot names, or a name is empty or repeated. Or the model is already bound to other
    /// names or another order.</exception>
    public static NamedRegressionModel WithFeatureNames(this IRegressionModel model, IDataView view, string features = "Features")
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(view);
        var column = Columns.Find(view.Schema, features);
        CheckWidth(model, FeatureReader.CheckWidth(column), features);
        return new NamedRegressionModel(model, NamedRegressionModel.ReadNames(column, nameof(features)), nameof(features));
    }

    /// <summary>Reads a training view once and fits an Axiotypic regressor to the collected rows.</summary>
    /// <typeparam name="TModel">The model type produced by the regressor.</typeparam>
    /// <param name="regressor">The training plan, such as a regression pipeline.</param>
    /// <param name="view">Training observations with features and a numeric target for each row.</param>
    /// <param name="features">Name of a fixed-length vector column of Single or Double values.</param>
    /// <param name="label">Name of a scalar Single or Double column containing the observed targets.</param>
    /// <param name="cancellationToken">Checked before reading each row and passed to the regressor.</param>
    /// <returns>The model fitted to the full matrix and targets in cursor order.</returns>
    /// <remarks>
    /// Training holds all rows in memory, even when the view supplies sparse vectors. Omitted slots become
    /// zeros. The adapter requires finite values even if the regressor itself accepts missing features.
    /// The adapter passes through exceptions from the regressor. Ordinary least squares requires linearly
    /// independent columns, including the intercept. No column can be a linear combination of the others.
    /// </remarks>
    /// <example>
    /// Ordinary least squares chooses the line with the smallest sum of squared prediction errors.
    /// Here all three points lie on <c>y = 1 + 2x</c>, so at <c>x = 4</c> the prediction is 9.
    /// <code>
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.MLNet;
    ///
    /// var train = DataViews.FromMatrix(Tensor.Create&lt;double&gt;([1, 2, 3], [3, 1]), [3, 5, 7]);
    /// var model = Regressors.OrdinaryLeastSquares().Fit(train);
    /// var query = DataViews.FromMatrix(Tensor.Create&lt;double&gt;([4], [1, 1]));
    /// var prediction = model.Predict(query)[0]; // About 9
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The regressor, view or a column name is null.</exception>
    /// <exception cref="ArgumentException">A required column is missing or has the wrong type.</exception>
    /// <exception cref="InvalidOperationException">For example, ordinary least squares cannot estimate
    /// unique coefficients because the design matrix is rank deficient.</exception>
    /// <exception cref="InvalidDataException">A feature or label is nonfinite, or a vector differs in
    /// length from its schema.</exception>
    /// <exception cref="OverflowException">The training data exceed the indexing range of an array.</exception>
    /// <exception cref="OperationCanceledException">The read or fit was canceled.</exception>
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

    /// <summary>Predicts one number per row in batches and returns the full set of double-precision results.</summary>
    /// <param name="model">A fitted Axiotypic regression model.</param>
    /// <param name="view">The rows to score. Only the feature column is read.</param>
    /// <param name="features">Name of a fixed-length Single or Double vector column with one slot per
    /// model feature, in training order.</param>
    /// <param name="batchRows">Positive maximum number of input rows to buffer at a time. The default is 256.</param>
    /// <param name="cancellationToken">Checked before reading each row. It cannot interrupt a cursor
    /// operation or a prediction already in progress.</param>
    /// <returns>A new array of predictions in cursor order, empty if the view has no rows.</returns>
    /// <remarks>
    /// The batch size limits the input buffer. The output still grows with the number of rows.
    /// A <see cref="NamedRegressionModel"/> also requires matching slot names, which the adapter checks before the first row.
    /// Any other model uses the slots by position.
    /// To keep the other columns and read predictions as single-precision ML.NET scores, use
    /// <see cref="ScoredDataView"/>. To process and discard batches yourself, use <see cref="DataViewBatchReader"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The model, view or feature column name is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="batchRows"/> is less than one.</exception>
    /// <exception cref="ArgumentException">The feature column is missing, has the wrong type or has a
    /// different width from the model, or its slot names do not match those of a <see cref="NamedRegressionModel"/>.</exception>
    /// <exception cref="InvalidDataException">A feature is nonfinite or a row has the wrong vector length.</exception>
    /// <exception cref="OverflowException">The buffer or result exceeds the indexing range of an array,
    /// or a prediction is outside the finite double range.</exception>
    /// <exception cref="OperationCanceledException">The read was canceled.</exception>
    public static double[] Predict(this IRegressionModel model, IDataView view, string features = "Features",
        int batchRows = DataViewBatchReader.DefaultBatchRows, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        using var reader = new DataViewBatchReader(view, features, null, batchRows, model, cancellationToken);
        var scores = new List<double>();
        while (reader.Read())
        {
            var start = scores.Count;
            CollectionsMarshal.SetCount(scores, checked(start + reader.RowCount));
            model.PredictInto(reader.Features, CollectionsMarshal.AsSpan(scores)[start..]);
        }

        return [.. scores];
    }

    /// <summary>Checks the width of a feature column and, if the model has feature names, the slot names.</summary>
    internal static void CheckFeatures(IRegressionModel model, DataViewSchema.Column column, string parameterName = "features")
    {
        CheckWidth(model, FeatureReader.CheckWidth(column, parameterName), column.Name);
        (model as NamedRegressionModel)?.CheckNames(column, parameterName);
    }

    private static void CheckWidth(IRegressionModel model, int width, string features)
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
