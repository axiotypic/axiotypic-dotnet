// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Statistics.Bayesian;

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
        var terms = distribution.LogDensities(observed, _owner, nameof(distribution), out var data);
        Reserve(name);
        _outcomes.Add(new(name, data.Length, distribution.Mean, Multivariate: distribution));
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
