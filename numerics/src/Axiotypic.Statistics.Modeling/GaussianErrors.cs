// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Modeling;

/// <summary>The standard errors of a least-squares fit, and how far rounding could change them.</summary>
/// <remarks>
/// A fit and its predictor both use this, so they give the same bits and refuse the same fits. It needs no training rows. Any
/// number of threads can use it at once.
/// </remarks>
internal sealed class GaussianErrors
{
    /// <summary>What a fit says if its movement is more than <see cref="RegressionRounding.Largest"/>.</summary>
    /// <remarks>The predictors are the usual cause. The last sentences are for a fit in which they are not.</remarks>
    public const string LostDigits = RegressionRounding.LostDigits + " If neither is the case, subtract an origin from the " +
        "response. If the response is not far from zero either, the model fits it almost exactly.";

    private readonly MultipleLinearRegressionPredictor? _solver;
    private readonly ReadOnlyMemory<double> _coefficients;
    private readonly ReadOnlyMemory<double> _factor;
    private readonly Scaled _residualNorm;
    private readonly int _degreesOfFreedom;
    private readonly Lazy<RegressionRounding> _rounding;
    private readonly Lazy<RegressionRounding> _roundingLimit;

    /// <param name="solver">The scaled weights, or null for a design with only an intercept.</param>
    /// <param name="coefficients">The rounded estimates in schema order.</param>
    /// <param name="factor">The covariance factor in the solver's coordinates, or empty for a design with only an intercept.</param>
    /// <param name="residualNorm">The length of the residuals.</param>
    /// <param name="degreesOfFreedom">The residual degrees of freedom. Without any, there are no standard errors.</param>
    public GaussianErrors(MultipleLinearRegressionPredictor? solver, ReadOnlyMemory<double> coefficients,
        ReadOnlyMemory<double> factor, Scaled residualNorm, int degreesOfFreedom)
    {
        _solver = solver;
        _coefficients = coefficients;
        _factor = factor;
        _residualNorm = residualNorm;
        _degreesOfFreedom = degreesOfFreedom;
        _rounding = new(MeasureRounding);
        _roundingLimit = new(LimitRounding);
    }

    /// <summary>Gets the residual standard deviation, with its power of two kept apart until the predictor's scale is known.</summary>
    public Scaled Sigma => new(_residualNorm.Value / Math.Sqrt(_degreesOfFreedom), _residualNorm.Exponent);

    /// <summary>Gets how rounding could change the fit.</summary>
    public RegressionRounding Rounding => _rounding.Value;

    /// <summary>Gets numbers that those of <see cref="Rounding"/> cannot exceed, in far less time.</summary>
    public RegressionRounding RoundingLimit => _roundingLimit.Value;

    private int Rank => _coefficients.Length;

    private int ObservationCount => _degreesOfFreedom + Rank;

    private bool IsExact => _residualNorm.Value == 0;

    /// <summary>Gets the standard error of an intercept that is the only coefficient.</summary>
    /// <remarks>
    /// The residual deviation can overflow before division by √n. A contrast can also lift a subnormal error back into range, so
    /// this leaves the power of two apart until the weight is known.
    /// </remarks>
    public static Scaled GetInterceptError(Scaled residualNorm, int degreesOfFreedom, int observations) => degreesOfFreedom > 0
        ? new Scaled(residualNorm.Value / Math.Sqrt(degreesOfFreedom) / Math.Sqrt(observations), residualNorm.Exponent)
        : new Scaled(double.NaN, 0);

    /// <summary>Writes numbers whose length is the standard error of a weighted sum of the coefficients.</summary>
    public void ApplyFactor(ReadOnlySpan<double> weights, Span<double> factor)
    {
        if (_solver is { } solver)
        {
            MultipleLinearRegressionResult.ApplyCovarianceFactor(weights, factor, _factor.Span, solver.Origins, solver.Exponents,
                Sigma, solver.HasIntercept);
        }
        else
        {
            var weight = new Scaled(weights[0], 0).Normalize();
            var error = GetInterceptError(_residualNorm, _degreesOfFreedom, ObservationCount);
            factor[0] = Math.ScaleB(weight.Value * error.Value, weight.Exponent + error.Exponent);
        }
    }

    /// <summary>Checks that rounding could not change the standard errors, the tests or the intervals.</summary>
    /// <exception cref="InvalidOperationException">It could.</exception>
    public void RequireDigits()
    {
        // The limit settles nearly every fit, and the rounding itself needs the inverse of a matrix.
        if (!(RoundingLimit.Factor <= RegressionRounding.Largest) && !(Rounding.Factor <= RegressionRounding.Largest))
        {
            throw new InvalidOperationException(RegressionRounding.DependentColumns);
        }

        if (!(RoundingLimit.Movement <= RegressionRounding.Largest) && !(Rounding.Movement <= RegressionRounding.Largest))
        {
            throw new InvalidOperationException(LostDigits);
        }
    }

    /// <summary>Gets the factor of <see cref="Rounding"/> from the design alone.</summary>
    /// <remarks>An exact fit has no rounding, but fits of the same design to other responses can have it.</remarks>
    public double GetDesignFactor() => _solver is null ? RegressionRounding.UnitRoundoff
        : MeasureColumns() is { } lengths ? RegressionRounding.GetFactorChange(lengths, _factor.Span)
        : double.PositiveInfinity;

    private RegressionRounding LimitRounding()
    {
        if (IsExact || _solver is not { } solver)
        {
            return Rounding;
        }

        // The solver divides each predictor by a power of two that leaves no value of two or more.
        var lengths = new Scaled[Rank];
        Array.Fill(lengths, new Scaled(2 * Math.Sqrt(ObservationCount), 0));
        return Measure(solver, lengths);
    }

    private RegressionRounding MeasureRounding()
    {
        if (IsExact)
        {
            // The rounded coefficients give every response exactly, so they are the least-squares solution.
            return default;
        }

        if (_solver is not { } solver)
        {
            // The design is a column of ones.
            var movement = Math.Abs(new Scaled(_coefficients.Span[0], 0).Ratio(Sigma)) * Math.Sqrt(ObservationCount) *
                RegressionRounding.UnitRoundoff;
            return new(movement, 0);
        }

        return MeasureColumns() is { } lengths ? Measure(solver, lengths)
            : new(double.PositiveInfinity, double.PositiveInfinity);
    }

    // Gets the length of each column of the design that the solver used, or null if the covariance factor is singular.
    private Scaled[]? MeasureColumns()
    {
        // The covariance factor is P R⁻¹ for the QR factorization A P = Q R of the design that the solver used. Its inverse is
        // R Pᵀ, whose columns have the lengths of those of A. A loaded fit has no rows, and this gives it the same result.
        var p = Rank;
        var factor = LuFactorization.Create(new ReadOnlyTensorSpan<double>(_factor.Span, [p, p]));
        if (factor.HasZeroPivot)
        {
            return null;
        }

        var inverse = factor.GetInverse();
        var lengths = new Scaled[p];
        for (var j = 0; j < p; j++)
        {
            var norm = new ScaledNorm();
            for (var i = 0; i < p; i++)
            {
                norm.Add(new Scaled(inverse[i, j], 0).Normalize());
            }

            lengths[j] = norm.Length;
        }

        return lengths;
    }

    private RegressionRounding Measure(MultipleLinearRegressionPredictor solver, Scaled[] lengths) =>
        RegressionRounding.Measure(solver.Estimates, lengths, _factor.Span, _residualNorm, _degreesOfFreedom);
}
