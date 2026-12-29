// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Microsoft.ML;
using Microsoft.ML.Data;

namespace Axiotypic.MachineLearning.MLNet;

/// <summary>An ML.NET estimator that fits an Axiotypic regressor. It uses only the public API of ML.NET.</summary>
/// <param name="regressor">The regressor, such as a pipeline.</param>
/// <param name="features">A column of Single or Double vectors with a fixed length.</param>
/// <param name="label">A column of Single or Double numbers.</param>
public sealed class RegressionStage<TModel>(IRegressor<TModel> regressor, string features = "Features", string label = "Label")
    : IEstimator<FittedRegressionStage> where TModel : IRegressionModel
{
    private readonly IRegressor<TModel> _regressor = regressor ?? throw new ArgumentNullException(nameof(regressor));

    /// <inheritdoc/>
    public FittedRegressionStage Fit(IDataView input) => new(_regressor.Fit(input, features, label), features);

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
