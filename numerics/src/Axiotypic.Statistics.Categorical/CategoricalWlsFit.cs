// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A linear model for functions of counts, fitted by least squares with a known weight for each function.</summary>
/// <remarks>
/// <para>
/// Each weight is the reciprocal of an estimated variance, and the fit treats it as known. So the scale is one. The fit does
/// not estimate a residual variance, and its standard errors do not depend on how well the model fits.
/// <see cref="SumOfSquares"/> is instead a chi-squared statistic for the model.
/// </para>
/// <para>
/// This is an approximation to maximum likelihood that needs no iteration. <see cref="Reference"/> shows which one. It needs
/// a large count behind every function. See
/// <see href="https://doi.org/10.2307/2528901">Grizzle, Starmer and Koch (1969)</see>.
/// </para>
/// </remarks>
public class CategoricalWlsFit
{
    private readonly WeightedLeastSquares _solution;
    private readonly double[] _fitted;
    private readonly double[] _residuals;

    /// <param name="columnRank">The rank of the design that contrasts refer to.</param>
    /// <param name="rows">The response, offset and weight of each row.</param>
    /// <param name="solution">The solution for these rows. The sum of squares can still be infinite.</param>
    internal CategoricalWlsFit(DesignRank columnRank, WlsRows rows, WeightedLeastSquares solution)
    {
        (ColumnRank, Rows, _solution) = (columnRank, rows, solution);
        _fitted = new double[rows.Response.Length];
        TensorPrimitives.Add(solution.Predictor, rows.Offset, _fitted);
        _residuals = new double[_fitted.Length];
        for (var row = 0; row < _residuals.Length; row++)
            _residuals[row] = solution.Roots[row] * (rows.Response[row] - rows.Offset[row] - solution.Predictor[row]);
        SumOfSquares = TensorPrimitives.SumOfSquares<double>(_residuals);
        PValue = DegreesOfFreedom == 0 || !double.IsFinite(SumOfSquares) ? double.NaN
            : new ChiSquaredDistribution(DegreesOfFreedom).UpperProbability(SumOfSquares);
    }

    /// <summary>Gets the source of the response and the weights, which is the approximation that this fit makes.</summary>
    public WlsReference Reference => Rows.Reference;

    /// <summary>Gets the rank of the design and its dependent columns. Contrasts refer to its schema.</summary>
    public DesignRank ColumnRank { get; }

    /// <summary>Gets the functions that were fitted, such as the logs of counts, one for each row.</summary>
    public ReadOnlySpan<double> Response => Rows.Response;

    /// <summary>Gets the weight of each row, the reciprocal of the variance of its response.</summary>
    public ReadOnlySpan<double> Weights => Rows.Weights;

    /// <summary>Gets the fitted value of each row on the scale of the response, with any offset.</summary>
    public ReadOnlySpan<double> FittedValues => _fitted;

    /// <summary>Gets the response less its fitted value, times the root of its weight. The unit is one standard error of the
    /// response.</summary>
    /// <remarks>The variance of a residual is below one, because the fit follows each response to some extent.</remarks>
    public ReadOnlySpan<double> Residuals => _residuals;

    /// <summary>Gets the sum of the squared residuals. In large samples it has a chi-squared distribution if the model is true.
    /// </summary>
    public double SumOfSquares { get; }

    /// <summary>Gets the number of independent columns, with those that a sampling plan forces into the model.</summary>
    public int Rank => ColumnRank.Rank;

    /// <summary>Gets the number of functions less the rank.</summary>
    /// <remarks>The fitted counts of a larger model can vary in fewer directions. For <see cref="WlsReference.LargerModel"/>
    /// this is therefore the rank of that model less the rank of this one.</remarks>
    public int DegreesOfFreedom => Rows.Dimension - Rank;

    /// <summary>Gets the chi-squared probability of a sum of squares at least this large if the model is true.</summary>
    /// <remarks>It is NaN if no degrees of freedom are left, because the fit is then exact.</remarks>
    public double PValue { get; }

    /// <summary>Gets the rows with the source of their response and weights.</summary>
    internal WlsRows Rows { get; }

    /// <summary>Estimates linear functions of the coefficients, such as one coefficient or the difference between two.</summary>
    /// <param name="contrast">A contrast on the schema of <see cref="ColumnRank"/>.</param>
    /// <returns>The estimates with their joint covariance. They do not include an offset.</returns>
    /// <exception cref="ArgumentException">The contrast has another schema, or the design cannot determine one of its rows.
    /// </exception>
    /// <exception cref="OverflowException">An estimate or a variance is outside the range of a double.</exception>
    public TableEstimate Estimate(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        var weights = ColumnSpace.Project(ColumnRank, contrast, nameof(contrast), nameof(ColumnRank), "design");
        return _solution.Estimate(weights, contrast.RowCount);
    }

    /// <summary>Whether this model contains every model that a smaller fit with the same weights can describe.</summary>
    internal bool Contains(CategoricalWlsFit reduced) => _solution.Contains(reduced._solution);
}
