// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Bayesian;

public sealed partial class Model
{
    /// <summary>Copies a matrix and adds one joint normal log likelihood per row.</summary>
    /// <param name="name">The name of the measurements.</param>
    /// <param name="distribution">The means and common covariance.</param>
    /// <param name="observed">
    /// A nonempty matrix. NaN marks a missing measurement. Each row uses only its observed columns.
    /// A row with no measurements contributes zero to the log likelihood.
    /// </param>
    /// <remarks>
    /// Leave-one-out scores omit whole rows. Prediction and simulation return complete rows in row order,
    /// including fresh values for missing entries. They do not condition on any observed entry of the row.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, the matrix contains an infinity, or its shape or the distribution does not fit.
    /// </exception>
    public void Observe(string name, MultivariateNormal distribution, ReadOnlyTensorSpan<double> observed)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        if (observed.Rank != 2 || observed.Lengths[0] == 0 || observed.Lengths[1] != distribution.Columns)
        {
            throw new ArgumentException("Supply a nonempty matrix with one column per measurement.", nameof(observed));
        }

        var rows = checked((int)observed.Lengths[0]);
        var count = distribution.Validate(_owner, rows, nameof(distribution));
        var data = new double[count];
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < distribution.Columns; j++)
            {
                var value = observed[i, j];
                if (double.IsInfinity(value))
                {
                    throw new ArgumentException($"Infinite measurement at row {i}, column {j}.", nameof(observed));
                }

                data[i * distribution.Columns + j] = value;
            }
        }

        var terms = new Expr(Operation.MultivariateNormal, rows, distribution.Mean, distribution.Parameters)
        {
            Multivariate = new MultivariateNormalNode(distribution, data),
        };
        Reserve(name);
        _outcomes.Add(new(name, count, distribution.Mean, Multivariate: distribution));
        _observations.Add(new(name, nameof(MultivariateNormal), LikelihoodKind.Density, terms, data, null));
        AddFactor(Functions.Sum(terms));
    }

    /// <summary>Declares future normal rows without adding evidence. Predictions list all entries in row order.</summary>
    /// <param name="name">The name of the outcome.</param>
    /// <param name="distribution">The means and common covariance.</param>
    /// <param name="count">The positive number of rows.</param>
    /// <exception cref="ArgumentException">The name, row count or distribution is invalid for this model.</exception>
    public void Outcome(string name, MultivariateNormal distribution, int count)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        var length = distribution.Validate(_owner, count, nameof(distribution));
        Reserve(name);
        _outcomes.Add(new(name, length, distribution.Mean, Multivariate: distribution));
    }
}
