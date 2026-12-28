// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>A fitted regression as an ML.NET transformer that adds a <c>Score</c> column.</summary>
/// <param name="model">The fitted model.</param>
/// <param name="features">The column with the features of the model.</param>
public sealed class FittedRegressionStage(IRegressionModel model, string features = "Features") : ITransformer
{
    /// <summary>The fitted model. Save it with its own format.</summary>
    public IRegressionModel Model { get; } = model ?? throw new ArgumentNullException(nameof(model));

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
