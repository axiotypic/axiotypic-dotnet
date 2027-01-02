// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>Uses an existing Axiotypic regression model to add an ML.NET <c>Score</c> column.</summary>
/// <param name="model">A fitted model that predicts one number per row.</param>
/// <param name="features">Name of a fixed-length Single or Double vector column with one slot per model feature.</param>
/// <remarks>
/// Use this transformer to score rows without fitting again. It requires no label column.
/// The adapter checks the feature column type and vector length. Keep the same slot order and units as training.
/// To check the order as well, pass a <see cref="NamedRegressionModel"/>.
/// <para>ML.NET cannot save this stage, even inside a chain. Save the fitted ML.NET preprocessing
/// steps separately from the Axiotypic model. For a supported <see cref="FittedPipeline{TModel}"/>,
/// use its own save method. After loading both parts, wrap the restored model in a new stage with the
/// same feature column name and append it to the restored preprocessing steps.</para>
/// </remarks>
/// <exception cref="ArgumentNullException"><paramref name="model"/> is null.</exception>
public sealed class FittedRegressionStage(IRegressionModel model, string features = "Features") : ITransformer
{
    /// <summary>Gets the fitted model. Use it directly for double-precision predictions.</summary>
    public IRegressionModel Model { get; } = model ?? throw new ArgumentNullException(nameof(model));

    /// <summary>Gets whether the transformer can score a single row independently. Always true.</summary>
    public bool IsRowToRowMapper => true;

    /// <summary>Checks the feature column against the fitted model without reading any rows.</summary>
    /// <param name="inputSchema">The scoring schema, with or without a label.</param>
    /// <returns>The input schema with a scalar Single column named <c>Score</c> appended.</returns>
    /// <exception cref="ArgumentNullException">The schema or feature column name is null.</exception>
    /// <exception cref="ArgumentException">The feature column is missing or has the wrong type, width or slot names.</exception>
    public DataViewSchema GetOutputSchema(DataViewSchema inputSchema) => new ScoredDataView(inputSchema, Model, features).Schema;

    /// <summary>Creates a mapping that scores one input row at a time.</summary>
    /// <param name="inputSchema">The exact schema instance that the input rows will use.</param>
    /// <returns>A mapper that forwards the input columns and computes <c>Score</c> on request.
    /// Use its dependencies to activate the required columns on the input row.</returns>
    /// <exception cref="ArgumentNullException">The schema or feature column name is null.</exception>
    /// <exception cref="ArgumentException">The feature column is missing or has the wrong type, width or slot names.</exception>
    public IRowToRowMapper GetRowToRowMapper(DataViewSchema inputSchema) => new ScoredDataView(inputSchema, Model, features);

    /// <summary>Creates a view that computes a single-precision prediction each time a score is read.</summary>
    /// <param name="input">Rows with the same feature layout used for training.</param>
    /// <returns>A <see cref="ScoredDataView"/> that preserves the input columns and row identifiers.
    /// Only reading a score triggers prediction. Use <see cref="DataViews.Predict"/> for an array of doubles.</returns>
    /// <exception cref="ArgumentNullException">The input or feature column name is null.</exception>
    /// <exception cref="ArgumentException">The feature column is missing or has the wrong type, width or slot names.</exception>
    public IDataView Transform(IDataView input) => new ScoredDataView(input, Model, features);

    /// <summary>Rejects attempts to save this stage in an ML.NET model file.</summary>
    /// <param name="ctx">The ML.NET writer supplied by the caller.</param>
    /// <exception cref="NotSupportedException">Always thrown. Save the preceding ML.NET transforms and the
    /// supported Axiotypic pipeline separately.</exception>
    void ICanSaveModel.Save(ModelSaveContext ctx) => throw new NotSupportedException(
        "ML.NET cannot save this stage. Save the ML.NET stages with ML.NET and the regression with FittedPipeline.Save.");
}
