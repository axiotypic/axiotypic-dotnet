// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A Grizzle–Starmer–Koch fit to functions of counts with their joint covariance at unit scale.</summary>
/// <remarks>
/// Fixed combinations of functions constrain the coefficients exactly. Only the remaining coefficients cost
/// degrees of freedom. The fit retains the supplied functions and the original design schema.
/// </remarks>
public sealed class GskFit
{
    private readonly GskProjection.Column[] _units;
    private readonly TableRestriction? _restriction;
    private readonly GlsFit? _solution;
    private readonly double[] _fitted;
    private readonly double[] _residuals;

    internal GskFit(TableEstimate functions, DesignMatrix design, DesignRank rank, GskProjection.Column[] units,
        TableRestriction? restriction, GlsFit? solution, int covarianceRank, double sumOfSquares)
    {
        _units = units;
        (Functions, ColumnRank, _restriction, _solution) = (functions, rank, restriction, solution);
        (CovarianceRank, SumOfSquares) = (covarianceRank, sumOfSquares);
        if (!double.IsFinite(SumOfSquares))
            throw new OverflowException("The sum of squares overflowed.");
        PValue = DegreesOfFreedom == 0 ? double.NaN
            : new ChiSquaredDistribution(DegreesOfFreedom).UpperProbability(SumOfSquares);

        _fitted = new double[design.RowCount];
        _residuals = new double[design.RowCount];
        var row = new double[rank.Rank];
        var free = new double[ParameterCount];
        for (var i = 0; i < design.RowCount; i++)
        {
            for (var j = 0; j < row.Length; j++)
                row[j] = design[i, rank.IndependentColumns[j].Index];
            _fitted[i] = Evaluate(row, free);
            _residuals[i] = functions.Values[i] - _fitted[i];
            if (!double.IsFinite(_residuals[i]))
                throw new OverflowException("A fitted value or residual overflowed.");
        }
    }

    /// <summary>Gets the original functions in design row order, with their covariance.</summary>
    public TableEstimate Functions { get; }

    /// <summary>Gets the independent columns and aliases before applying the fixed combinations.</summary>
    public DesignRank ColumnRank { get; }

    /// <summary>Gets the number of independent directions retained from the covariance.</summary>
    public int CovarianceRank { get; }

    /// <summary>Gets the number of independent coefficients left free by the fixed combinations.</summary>
    public int ParameterCount => ColumnRank.Rank - (_restriction?.Count ?? 0);

    /// <summary>Gets the covariance rank less the number of free parameters.</summary>
    public int DegreesOfFreedom => CovarianceRank - ParameterCount;

    /// <summary>Gets the fitted means of the original functions, including any fixed combinations.</summary>
    public ReadOnlySpan<double> FittedValues => _fitted;

    /// <summary>Gets the observed functions less their fitted values in the original units.</summary>
    public ReadOnlySpan<double> Residuals => _residuals;

    /// <summary>Gets the sum of squared whitened residuals in the retained directions.</summary>
    public double SumOfSquares { get; }

    /// <summary>Gets the large-sample chi-squared upper probability, or NaN for a saturated fit.</summary>
    public double PValue { get; }

    /// <summary>Estimates contrasts of the original coefficients, with their joint covariance.</summary>
    /// <remarks>A fixed combination has its prescribed value and a standard error of zero.</remarks>
    /// <exception cref="ArgumentException">The contrast has another schema or contains a nonestimable row.</exception>
    /// <exception cref="OverflowException">An estimate or variance exceeds the range of a double.</exception>
    public TableEstimate Estimate(Contrast contrast)
    {
        ArgumentNullException.ThrowIfNull(contrast);
        var rows = ColumnSpace.Project(ColumnRank, contrast, nameof(contrast), nameof(ColumnRank), "design");
        var free = new double[ParameterCount];
        var values = new double[contrast.RowCount];
        var directions = new double[checked(values.Length * ParameterCount)];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = Evaluate(rows.AsSpan(i * ColumnRank.Rank, ColumnRank.Rank), free);
            if (_solution is null)
                continue;

            for (var j = 0; j < free.Length; j++)
            {
                for (var k = 0; k < free.Length; k++)
                    directions[i * free.Length + k] += free[j] * _solution.CovarianceFactor[j, k];
            }
        }

        return new TableEstimate(values, directions, []);
    }

    // A row of the design and a contrast both act on the original coefficients. Use the same change of basis for both.
    private double Evaluate(Span<double> row, Span<double> free)
    {
        DoubleDouble estimate = 0;
        for (var j = 0; j < row.Length; j++)
        {
            row[j] /= _units[j].Scale;
            estimate += (DoubleDouble)row[j] * _units[j].Center;
        }

        if (_restriction is null)
            row.CopyTo(free);
        else
            estimate += _restriction.Reduce(row, free);
        if (_solution is null)
            return estimate.High;

        var coefficients = _solution.Coefficients.AsReadOnlySpan();
        for (var j = 0; j < free.Length; j++)
            estimate += (DoubleDouble)free[j] * coefficients[j];
        return estimate.High;
    }
}
