// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.LinearAlgebra;

/// <summary>A least-squares solution with one fitted value and residual per observation.</summary>
public class LeastSquaresResult
{
    private readonly double[] _coefficients;
    private readonly double[] _fitted;
    private readonly double[] _residuals;
    private readonly Scaled _norm;

    internal LeastSquaresResult(LeastSquares.Solution solution)
        : this(solution.Estimates.Coefficients, solution.Fitted, solution.Residuals,
            solution.Estimates.Coefficients.Length, solution.ResidualNorm)
    {
        IsComplete = solution.IsComplete;
        ExceptionalResiduals = solution.ExceptionalResiduals;
    }

    internal LeastSquaresResult(double[] coefficients, double[] fitted, double[] residuals,
        int rank, Scaled residualNorm)
    {
        _coefficients = coefficients;
        _fitted = fitted;
        _residuals = residuals;
        Rank = rank;
        _norm = residualNorm.Normalize();
        ResidualNorm = residualNorm.Restore();
        ResidualSumOfSquares = ResidualNorm * ResidualNorm;
    }

    /// <summary>Coefficients in input column order, with an estimated intercept first if present.</summary>
    public ReadOnlySpan<double> Coefficients => _coefficients;

    /// <summary>Estimated responses in observation order.</summary>
    public ReadOnlySpan<double> FittedValues => _fitted;

    /// <summary>Observed minus fitted responses, calculated with compensated products and sums.</summary>
    public ReadOnlySpan<double> Residuals => _residuals;

    /// <summary>Number of observations.</summary>
    public int ObservationCount => _fitted.Length;

    /// <summary>Numerical rank of the retained design.</summary>
    public int Rank { get; }

    /// <summary>Residual degrees of freedom, observation count minus rank.</summary>
    public int DegreesOfFreedom => ObservationCount - Rank;

    // Whether the residuals hold what the caller removed from each response by rounding it.
    internal bool IsComplete { get; init; }

    // What rounding took from the coefficient of a model that has only an intercept. SolveMean finds it after it subtracts an
    // origin, and otherwise it is zero.
    internal double MeanRounding { get; init; }

    // Only a nonzero residual outside the normal range has a separate exponent.
    internal Scaled[]? ExceptionalResiduals { get; init; }

    // The state behind the residual properties, for saving. ResidualNorm can round or leave the range of a double.
    internal Scaled ScaledResidualNorm => _norm;

    // A view of the array, which nothing changes after the solve. A fit in Regression reads it without a copy.
    internal ReadOnlyMemory<double> CoefficientMemory => _coefficients;

    /// <summary>Euclidean residual norm, computed before squaring.</summary>
    public double ResidualNorm { get; }

    /// <summary>Natural log of the norm before conversion to double, or negative infinity for an exact fit.</summary>
    public double LogResidualNorm => Math.Log(_norm.Value) + _norm.Exponent * Math.Log(2);

    /// <summary>Residual norm divided by the square root of residual degrees of freedom, or NaN for a saturated fit.</summary>
    public double ResidualStandardDeviation => DegreesOfFreedom > 0
        ? Math.ScaleB(_norm.Value / Math.Sqrt(DegreesOfFreedom), _norm.Exponent) : double.NaN;

    /// <summary>Returns ‖other residuals − residuals‖ / ‖residuals‖ for two fits with aligned observations.</summary>
    /// <remarks>The ratio is infinite when only this fit is exact, and NaN when both are.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is null.</exception>
    /// <exception cref="ArgumentException">The fits have different numbers of observations.</exception>
    public double RelativeResidualDifference(LeastSquaresResult other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ObservationCount != other.ObservationCount)
        {
            throw new ArgumentException("The fits must have the same number of observations.", nameof(other));
        }

        var difference = new ScaledNorm();
        for (var i = 0; i < ObservationCount; i++)
        {
            if (ExceptionalResiduals is not null || other.ExceptionalResiduals is not null)
            {
                difference.Add(other.Residual(i).Subtract(Residual(i)).Normalize());
                continue;
            }

            var a = other.Residuals[i];
            var b = Residuals[i];
            var delta = a - b;
            // Only halve when the subtraction itself overflows. This preserves subnormal differences.
            var term = double.IsFinite(delta) ? new Scaled(delta, 0)
                : new Scaled((a / 2) - (b / 2), 1);
            difference.Add(term.Normalize());
        }

        return difference.Length.Ratio(_norm);
    }

    private Scaled Residual(int index) => ExceptionalResiduals?[index] is { Value: not 0 } scaled
        ? scaled : new Scaled(_residuals[index], 0);

    /// <summary>Residual sum of squares.</summary>
    public double ResidualSumOfSquares { get; }
}
