// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Wraps an Axiotypic regression plan as an ML.NET estimator.</summary>
/// <typeparam name="TModel">The model produced by the Axiotypic plan, including any fitted pipeline steps.</typeparam>
/// <param name="regressor">The plan to fit each time ML.NET calls <see cref="Fit"/>.</param>
/// <param name="features">Name of a fixed-length Single or Double vector column.</param>
/// <param name="label">Name of a scalar Single or Double column holding the target to predict.</param>
/// <param name="bindFeatureNames">True to require the slot names of the training view, in the same order, in each view
/// that the fitted stage scores. The default uses slots by position and ignores their names.</param>
/// <remarks>
/// Use this stage when ML.NET should train the model, for example once per training fold in cross-validation.
/// If the model is already fitted, wrap it in <see cref="FittedRegressionStage"/> instead.
/// Fitting accepts Single or Double labels. The fitted stage adds a Single <c>Score</c> and leaves
/// the label type unchanged. ML.NET's regression evaluator requires Single labels as well as Single
/// scores, including when evaluating each fold in cross-validation. To train on Double labels there, add a
/// second label with <see cref="DataViews.WithSingleLabel"/> and give its name to the evaluator alone.
/// </remarks>
/// <example>
/// A mean regressor predicts the average training target for every row. Here that is <c>(2 + 6) / 2 = 4</c>.
/// Only the training view needs a label.
/// <code>
/// using System.Linq;
/// using System.Numerics.Tensors;
/// using Axiotypic.MachineLearning;
/// using Axiotypic.MachineLearning.MLNet;
/// using Microsoft.ML;
/// using Microsoft.ML.Data;
///
/// var training = DataViews.FromMatrix(Tensor.Create&lt;double&gt;([1, 3], [2, 1]), [2, 6]);
/// var stage = new RegressionStage&lt;MeanRegressionModel&gt;(Regressors.Mean());
/// var fitted = stage.Fit(training);
/// var query = DataViews.FromMatrix(Tensor.Create&lt;double&gt;([5], [1, 1]));
/// var score = fitted.Transform(query).GetColumn&lt;float&gt;("Score").Single(); // 4
/// </code>
/// </example>
/// <exception cref="ArgumentNullException"><paramref name="regressor"/> is null.</exception>
public sealed class RegressionStage<TModel>(IRegressor<TModel> regressor, string features = "Features", string label = "Label",
    bool bindFeatureNames = false) : IEstimator<FittedRegressionStage> where TModel : IRegressionModel
{
    private readonly IRegressor<TModel> _regressor = regressor ?? throw new ArgumentNullException(nameof(regressor));

    /// <summary>Trains a fresh regression model and wraps it for use in an ML.NET pipeline.</summary>
    /// <param name="input">Training rows with both the configured feature and label columns.</param>
    /// <returns>A transformer that uses the fitted model and the same feature column name for scoring.</returns>
    /// <remarks>Like <see cref="DataViews.Fit{TModel}"/>, this reads the view once and holds all training
    /// rows in memory. It expands sparse vectors and requires finite features and targets.
    /// Exceptions from the underlying regressor propagate to the caller.
    /// <para>If the stage binds feature names, it checks them before training. The <see cref="FittedRegressionStage.Model"/>
    /// of the result is then a <see cref="NamedRegressionModel"/> that holds the trained model.</para></remarks>
    /// <exception cref="ArgumentNullException">The input or a configured column name is null.</exception>
    /// <exception cref="ArgumentException">A required column is missing or has the wrong type. Or the stage binds
    /// feature names, and a slot name is missing, empty or repeated.</exception>
    /// <exception cref="InvalidOperationException">For example, ordinary least squares cannot estimate
    /// unique coefficients because the design matrix is rank deficient.</exception>
    /// <exception cref="InvalidDataException">A feature or label is nonfinite, or a vector differs in
    /// length from its schema.</exception>
    public FittedRegressionStage Fit(IDataView input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!bindFeatureNames)
        {
            return new(_regressor.Fit(input, features, label), features);
        }

        var column = Columns.Find(input.Schema, features);
        _ = FeatureReader.CheckWidth(column);
        var names = NamedRegressionModel.ReadNames(column, nameof(features));
        return new(new NamedRegressionModel(_regressor.Fit(input, features, label), names, nameof(features)), features);
    }

    /// <summary>Checks the training column types and describes the output before fitting.</summary>
    /// <param name="inputSchema">Column names and types provided by the preceding stage.</param>
    /// <returns>The input shape with a scalar Single column named <c>Score</c>.</returns>
    /// <remarks>This checks that the feature vectors have a fixed size. It does not inspect individual rows.
    /// If the stage binds feature names, the feature column must declare slot names. Only <see cref="Fit"/> can check
    /// their text, because the shape does not hold it.
    /// The adapter uses ML.NET's custom mapping to describe the score column without reading data.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="inputSchema"/> is null.</exception>
    /// <exception cref="ArgumentException">A required column is missing, holds keys or has the wrong type. Or the stage
    /// binds feature names, and the feature column declares none.</exception>
    public SchemaShape GetOutputSchema(SchemaShape inputSchema)
    {
        ArgumentNullException.ThrowIfNull(inputSchema);
        var vector = Check(features, SchemaShape.Column.VectorKind.Vector, "a vector of Single or Double with a fixed length");
        if (bindFeatureNames && !vector.Annotations.Any(annotation => annotation.Name == "SlotNames" &&
            annotation.Kind == SchemaShape.Column.VectorKind.Vector && annotation.ItemType == TextDataViewType.Instance))
        {
            throw new ArgumentException($"Column '{features}' has no slot names, so the stage cannot bind them.", nameof(inputSchema));
        }

        _ = Check(label, SchemaShape.Column.VectorKind.Scalar, "a Single or Double number");
        return new MLContext().Transforms.CustomMapping<NoInput, ScoreOutput>((_, _) => { }, contractName: null)
            .GetOutputSchema(inputSchema);

        SchemaShape.Column Check(string name, SchemaShape.Column.VectorKind kind, string expected)
        {
            if (inputSchema.Where(column => column.Name == name).ToArray() is not [.., var column])
            {
                throw new ArgumentException($"The stage before gives no column '{name}'.", nameof(inputSchema));
            }

            if (column.Kind != kind || column.IsKey ||
                (column.ItemType != NumberDataViewType.Single && column.ItemType != NumberDataViewType.Double))
            {
                throw new ArgumentException($"Column '{name}' must be {expected}, and not a key.", nameof(inputSchema));
            }

            return column;
        }
    }

    private sealed class NoInput;

    private sealed class ScoreOutput
    {
        public float Score { get; set; }
    }
}
