// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The estimates of a linear model whose errors have a known covariance, from <see cref="GeneralizedLeastSquares"/>.</summary>
/// <remarks>
/// <para>
/// This is not a <see cref="RegressionFit"/>. The robust errors, bootstraps and permutation tests of that class take the rows
/// or groups of rows as independent, and its files have no place for a covariance. So they do not accept this fit.
/// </para>
/// <para>
/// In these remarks, n is the number of observations, p the number of coefficients, X the design and Σ the covariance that the
/// caller gave. The rows of Σ are matched to those of X by position only.
/// </para>
/// </remarks>
public sealed class GeneralizedLeastSquaresFit
{
    private readonly double[] _means;
    private readonly double[] _residuals;
    private readonly double[] _whitened;
    private readonly double[] _errors;
    private readonly double[] _covariance;

    /// <param name="specification">The model.</param>
    /// <param name="covariance">The covariance of the errors.</param>
    /// <param name="scale">What the caller said about its scale.</param>
    /// <param name="solution">The solution.</param>
    /// <param name="factor">A matrix B by rows, for which B Bᵀ times 4 to the power of the exponent of the covariance is
    /// (Xᵀ Σ⁻¹ X)⁻¹.</param>
    internal GeneralizedLeastSquaresFit(RegressionSpec specification, ObservationCovariance covariance, CovarianceScale scale,
        GlsSolution solution, Scaled[] factor)
    {
        (Specification, ErrorCovariance, CovarianceScale) = (specification, covariance, scale);
        Coefficients = Schema.BindCoefficients(solution.Coefficients);
        Iterations = solution.Iterations;
        var n = ObservationCount;
        _means = new double[n];
        _residuals = new double[n];
        for (var i = 0; i < n; i++)
        {
            // A large offset can cancel most of the mean, so round only the sum.
            var offset = specification.OffsetAt(i);
            var scaled = Math.ScaleB(offset, -solution.Unit);
            _means[i] = double.IsFinite(scaled)
                ? Math.ScaleB((new DoublePair(scaled) + solution.Means[i]).High, solution.Unit)
                : offset + Math.ScaleB(solution.Means[i].High, solution.Unit);
            _residuals[i] = Math.ScaleB(solution.Residuals[i].High, solution.Unit);
            if (!double.IsFinite(_means[i]))
            {
                throw new OverflowException($"The fitted mean overflowed at row {i}.");
            }
        }

        _whitened = Array.ConvertAll(solution.White, value => Math.ScaleB(value, solution.WhiteExponent));
        var length = new Scaled(DenseMatrix.Norm(solution.White), solution.WhiteExponent).Normalize();
        SumOfSquares = Math.ScaleB(length.Value * length.Value, 2 * length.Exponent);
        LogLikelihood = GetLogLikelihood(length);

        // The square root of the scale, times that of the power of four in the covariance.
        var root = new Scaled(1, covariance.Exponent);
        if (scale == CovarianceScale.Known)
        {
            Scale = 1;
        }
        else if (DegreesOfFreedom > 0)
        {
            Scale = Math.ScaleB(length.Value * length.Value / DegreesOfFreedom, 2 * length.Exponent);
            root = new Scaled(length.Value / Math.Sqrt(DegreesOfFreedom), length.Exponent + covariance.Exponent);
        }

        var p = Rank;
        var rows = Array.ConvertAll(factor, value => Math.ScaleB(value.Value * root.Value, value.Exponent + root.Exponent));
        _covariance = CoefficientFactor.GetCovariance(rows, p);
        _errors = new double[p];
        for (var j = 0; j < p; j++)
        {
            _errors[j] = DenseMatrix.Norm(rows.AsSpan(j * p, p));
        }
    }

    /// <summary>Gets the model that was fitted.</summary>
    public RegressionSpec Specification { get; }

    /// <summary>Gets the covariance of the errors that the caller gave.</summary>
    public ObservationCovariance ErrorCovariance { get; }

    /// <summary>Gets whether that covariance was taken as known in full or only up to a common factor.</summary>
    public CovarianceScale CovarianceScale { get; }

    /// <summary>Gets the columns, category levels and transformations of the design.</summary>
    public DesignSchema Schema => Specification.Design.Schema;

    /// <summary>Gets the estimated coefficients in schema order. They do not depend on <see cref="CovarianceScale"/>.</summary>
    public CoefficientVector Coefficients { get; }

    /// <summary>Gets the number of independent columns of the design, which is all of them.</summary>
    public int Rank => Coefficients.Length;

    /// <summary>Gets the number of observations.</summary>
    public int ObservationCount => Specification.Design.RowCount;

    /// <summary>Gets the number of observations less the rank.</summary>
    public int DegreesOfFreedom => ObservationCount - Rank;

    /// <summary>Gets the number that multiplies the covariance of the errors, or null if it cannot be estimated.</summary>
    /// <remarks>
    /// It is 1 if the covariance is known in full. Otherwise it is <see cref="SumOfSquares"/> divided by
    /// <see cref="DegreesOfFreedom"/>, and null if there are none.
    /// </remarks>
    public double? Scale { get; }

    /// <summary>Gets the sum of the squares of <see cref="WhitenedResiduals"/>, before any division by the scale.</summary>
    /// <remarks>
    /// This is <c>(y − Xb)ᵀ Σ⁻¹ (y − Xb)</c>, which the coefficients minimize. If the covariance is known in full, the model is
    /// true and the errors are normal, it has a chi-squared distribution with <see cref="DegreesOfFreedom"/>. A value that is
    /// far larger says that the model or the covariance is wrong. The standard errors do not show that. For two models of the
    /// same response, offset and covariance, one of which contains the other, the difference between their sums measures what
    /// the extra terms add.
    /// </remarks>
    public double SumOfSquares { get; }

    /// <summary>Gets the covariance of the estimated coefficients in schema order.</summary>
    /// <remarks>
    /// This is <c>(Xᵀ Σ⁻¹ X)⁻¹</c> times <see cref="Scale"/>. If you multiply Σ by a number, the result is multiplied by it if
    /// the covariance is known in full. Otherwise it stays the same, because the estimated scale makes up for the number. An
    /// entry can be zero or infinite if the square of a standard error is outside the range of a double.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><see cref="Scale"/> is null.</exception>
    public ReadOnlyTensorSpan<double> Covariance
    {
        get
        {
            RequireScale();
            return new(_covariance, [Rank, Rank]);
        }
    }

    /// <summary>Gets the standard error of each coefficient in schema order.</summary>
    /// <remarks>
    /// If the covariance is known in full, they do not depend on the response, so they exist even if there are as many
    /// coefficients as observations. They are then no larger if the model fits badly.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><see cref="Scale"/> is null.</exception>
    public ReadOnlySpan<double> StandardErrors
    {
        get
        {
            RequireScale();
            return _errors;
        }
    }

    /// <summary>Gets the fitted mean of each row in units of the response, with any offset.</summary>
    public ReadOnlySpan<double> FittedValues => _means;

    /// <summary>Gets the response minus the fitted mean of each row, in units of the response.</summary>
    /// <remarks>They are correlated and unequally variable, as the errors are. With an intercept, they need not add up to
    /// zero.</remarks>
    public ReadOnlySpan<double> Residuals => _residuals;

    /// <summary>Gets the residuals after the change that makes the errors independent and equally variable.</summary>
    /// <remarks>
    /// They are <c>L⁻¹ (y − Xb)</c> for the lower triangular L with <c>L Lᵀ = Σ</c>. Entry i combines the residual of row i with
    /// those of the rows before it, so the entries depend on the order of the rows. If the errors are independent, entry i is
    /// residual i divided by its standard deviation. They are not divided by the square root of <see cref="Scale"/>.
    /// </remarks>
    public ReadOnlySpan<double> WhitenedResiduals => _whitened;

    /// <summary>Gets the maximized log likelihood of the response for normal errors, with its constants.</summary>
    /// <remarks>
    /// If the covariance is known in full, this is <c>−(n log 2π + log det Σ + Q) / 2</c>, where Q is
    /// <see cref="SumOfSquares"/>. Otherwise the covariance is multiplied by the number that maximizes the likelihood. That is
    /// Q / n and not <see cref="Scale"/>. The result is then <c>−(n log 2π + n + n log(Q / n) + log det Σ) / 2</c>. It is
    /// positive infinity if the model has as many coefficients as observations or fits every one exactly.
    /// </remarks>
    public double LogLikelihood { get; }

    /// <summary>Gets the number of solver steps. Each one after the first only removes rounding.</summary>
    public int Iterations { get; }

    private double GetLogLikelihood(Scaled length)
    {
        double n = ObservationCount;
        var constant = n * Math.Log(2 * Math.PI) + ErrorCovariance.LogDeterminant;
        if (CovarianceScale == CovarianceScale.Known)
        {
            return -(constant + SumOfSquares) / 2;
        }

        if (DegreesOfFreedom == 0 || length.Value == 0)
        {
            return double.PositiveInfinity;
        }

        var log = 2 * (Math.Log(length.Value) + length.Exponent * Math.Log(2)) - Math.Log(n);
        return -(constant + n + n * log) / 2;
    }

    private void RequireScale()
    {
        if (Scale is null)
        {
            throw new InvalidOperationException("No degrees of freedom are left to estimate the scale of the covariance.");
        }
    }
}
