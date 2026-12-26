// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Bayesian;

/// <summary>Independent normal rows with a common covariance between the columns.</summary>
/// <remarks>
/// The mean can be one value for the whole matrix, one per column, or one per entry in row order.
/// For either covariance form, the model rejects a position if the covariance cannot be factored in double
/// precision. To guard against rounding, each conditional variance must exceed the marginal variance times
/// 2⁻⁵² times the larger of the number of measurements in the factorization and the number of factors.
/// Prediction then throws <see cref="ArithmeticException"/> for an invalid covariance.
/// </remarks>
public sealed partial class MultivariateNormal
{
    private readonly Expr _scale;

    /// <summary>Scales each column of a correlation model by its standard deviation.</summary>
    /// <param name="mean">The means of the measurements.</param>
    /// <param name="correlation">The correlation matrix from <see cref="Model.CorrelationMatrix"/>.</param>
    /// <param name="standardDeviations">A positive standard deviation per column, or one for all columns.</param>
    /// <exception cref="ArgumentException">The scales have the wrong length or a constant scale is not positive.</exception>
    public MultivariateNormal(Expr mean, CorrelationExpr correlation, Expr standardDeviations)
    {
        ArgumentNullException.ThrowIfNull(mean);
        ArgumentNullException.ThrowIfNull(correlation);
        DistributionInputs.CheckPositive(standardDeviations, nameof(standardDeviations));
        Columns = correlation.Order;
        Mean = mean;
        _scale = standardDeviations;
        Parameters = WithScales(correlation.Correlations, nameof(standardDeviations));
    }

    private MultivariateNormal(Expr mean, Expr variances, Expr loadings, int columns, int factors)
    {
        Mean = mean;
        Columns = columns;
        Factors = factors;
        _scale = variances;
        Parameters = WithScales(loadings, nameof(variances));
    }

    /// <summary>Uses a factor model with covariance B R Bᵀ + diag(v).</summary>
    /// <param name="mean">The means of the measurements.</param>
    /// <param name="loadings">
    /// The rows of B, one per measurement, with one scalar expression per factor. The method copies the entries.
    /// </param>
    /// <param name="variances">The nonnegative residual variances v, one per measurement or one for all.</param>
    /// <param name="factorCorrelation">The correlation matrix R of the factors. Omit it for independent factors.</param>
    /// <returns>A distribution with the factors integrated out.</returns>
    /// <exception cref="ArgumentException">
    /// The loadings are empty, are not a rectangular array of scalars, or do not fit the factor correlation.
    /// The variances have the wrong length or a constant variance is negative.
    /// </exception>
    public static MultivariateNormal FromFactors(Expr mean, ReadOnlySpan<Expr[]> loadings, Expr variances,
        CorrelationExpr? factorCorrelation = null)
    {
        ArgumentNullException.ThrowIfNull(mean);
        ArgumentNullException.ThrowIfNull(variances);
        if (variances.Operation == Operation.Constant && Array.Exists(variances.Data!, x => x < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(variances));
        }

        if (loadings.IsEmpty || loadings[0] is not { Length: > 0 } first)
        {
            throw new ArgumentException("Supply a nonempty matrix of loadings.", nameof(loadings));
        }

        var factors = first.Length;
        if (factorCorrelation is not null && factorCorrelation.Order != factors)
        {
            throw new ArgumentException("Supply a correlation matrix of the factors.", nameof(factorCorrelation));
        }

        foreach (var row in loadings)
        {
            if (row?.Length != factors || Array.Exists(row, x => x is not { Length: 1 }))
            {
                throw new ArgumentException("Supply one scalar per measurement and factor.", nameof(loadings));
            }
        }

        // R = L Lᵀ. Let the graph differentiate B L, leaving the likelihood with independent factors.
        var entries = new Expr[checked(loadings.Length * factors)];
        var index = 0;
        foreach (var row in loadings)
        {
            for (var j = 0; j < factors; j++)
            {
                var value = row[j];
                if (factorCorrelation is { Cholesky: var lower })
                {
                    value *= lower[j, j];
                    for (var k = j + 1; k < factors; k++)
                    {
                        value += row[k] * lower[k, j];
                    }
                }

                entries[index++] = value;
            }
        }

        return new MultivariateNormal(mean, variances, Model.Pack(entries), loadings.Length, factors);
    }

    /// <summary>Gets the number of measurements in each row.</summary>
    public int Columns { get; }

    internal Expr Mean { get; }
    internal Expr Parameters { get; }
    internal int Factors { get; }

    // The first entries are the standard deviations or residual variances. The rest are the strict lower
    // triangle of the correlation matrix or the loadings for independent factors, in row order.
    private Expr WithScales(Expr entries, string parameter)
    {
        if (_scale.Length != 1 && _scale.Length != Columns)
        {
            throw new ArgumentException("Supply one value or one per column.", parameter);
        }

        var scales = _scale.Length == 1 ? Functions.Gather(_scale, new int[Columns]) : _scale;
        return new Expr(Operation.Concat, checked(Columns + entries.Length), scales, entries);
    }

    internal int Validate(object owner, int rows, string parameter)
    {
        var count = checked(rows * Columns);
        if (Mean.Length == count && count != Columns)
        {
            DistributionInputs.Validate(owner, count, null, parameter, ("mean", Mean));
        }
        else
        {
            DistributionInputs.Validate(owner, Columns, null, parameter, ("mean", Mean), ("scale", _scale));
        }

        if (Parameters.Owner is not null && Parameters.Owner != owner)
        {
            throw new ArgumentException("The covariance refers to another model.", parameter);
        }

        return count;
    }

    internal int MeanIndex(int row, int column) => Mean.Length == 1 ? 0 :
        Mean.Length == Columns ? column : row * Columns + column;
}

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

public sealed partial class ModelScope
{
    /// <inheritdoc cref="Model.Observe(string, MultivariateNormal, ReadOnlyTensorSpan{double})"/>
    public void Observe(string name, MultivariateNormal distribution, ReadOnlyTensorSpan<double> observed) =>
        _model.Observe(Qualify(name), distribution, observed);

    /// <inheritdoc cref="Model.Outcome(string, MultivariateNormal, int)"/>
    public void Outcome(string name, MultivariateNormal distribution, int count) =>
        _model.Outcome(Qualify(name), distribution, count);
}

public sealed partial class UpdateModel
{
    /// <inheritdoc cref="Model.Observe(string, MultivariateNormal, ReadOnlyTensorSpan{double})"/>
    public void Observe(string name, MultivariateNormal distribution, ReadOnlyTensorSpan<double> observed) =>
        _graph.Observe(name, distribution, observed);

    /// <inheritdoc cref="Model.Outcome(string, MultivariateNormal, int)"/>
    public void Outcome(string name, MultivariateNormal distribution, int count) =>
        _graph.Outcome(name, distribution, count);
}
