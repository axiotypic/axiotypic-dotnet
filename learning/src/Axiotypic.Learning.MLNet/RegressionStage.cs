// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.Learning.MLNet;

/// <summary>An ML.NET estimator that fits an Axiotypic regressor. It uses only the public API of ML.NET.</summary>
/// <param name="regressor">The regressor, such as a pipeline.</param>
/// <param name="features">A column of Single or Double vectors with a fixed length.</param>
/// <param name="label">A column of Single or Double numbers.</param>
public sealed class RegressionStage<TModel>(IRegressor<TModel> regressor, string features = "Features", string label = "Label")
    : IEstimator<FittedRegressionStage> where TModel : IRegressionModel
{
    /// <inheritdoc/>
    public FittedRegressionStage Fit(IDataView input) => new(regressor.Fit(input, features, label), features);

    /// <summary>Adds the score to the columns of the stage before.</summary>
    /// <remarks>ML.NET has no public way to describe a new column here. This asks a mapping of its own that adds the
    /// same column.</remarks>
    /// <exception cref="ArgumentException">A column is absent, or <see cref="Fit"/> would refuse its type.</exception>
    public SchemaShape GetOutputSchema(SchemaShape inputSchema)
    {
        ArgumentNullException.ThrowIfNull(inputSchema);
        Check(features, SchemaShape.Column.VectorKind.Vector, "a vector of Single or Double with a fixed length");
        Check(label, SchemaShape.Column.VectorKind.Scalar, "a Single or Double number");
        return new MLContext().Transforms.CustomMapping<NoInput, ScoreOutput>((_, _) => { }, contractName: null)
            .GetOutputSchema(inputSchema);

        void Check(string name, SchemaShape.Column.VectorKind kind, string expected)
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
        }
    }

    private sealed class NoInput;

    private sealed class ScoreOutput
    {
        public float Score { get; set; }
    }
}

/// <summary>A fitted regression as an ML.NET transformer that adds a <c>Score</c> column.</summary>
/// <param name="model">The fitted model.</param>
/// <param name="features">The column with the features of the model.</param>
public sealed class FittedRegressionStage(IRegressionModel model, string features = "Features") : ITransformer
{
    /// <summary>The fitted model. Save it with its own format.</summary>
    public IRegressionModel Model { get; } = model;

    /// <inheritdoc/>
    public bool IsRowToRowMapper => true;

    /// <inheritdoc/>
    public DataViewSchema GetOutputSchema(DataViewSchema inputSchema) => new ScoredDataView(inputSchema, Model, features).Schema;

    /// <inheritdoc/>
    public IRowToRowMapper GetRowToRowMapper(DataViewSchema inputSchema) => new ScoredDataView(inputSchema, Model, features);

    /// <inheritdoc/>
    public IDataView Transform(IDataView input) => new ScoredDataView(input, Model, features);

    /// <summary>Always fails, because the writer that ML.NET passes has no public members for content.</summary>
    /// <exception cref="NotSupportedException">Always.</exception>
    void ICanSaveModel.Save(ModelSaveContext ctx) => throw new NotSupportedException(
        "ML.NET cannot save this stage. Save the ML.NET stages with ML.NET and the regression with FittedPipeline.Save.");
}
