// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Regression;

/// <summary>The part of a least-squares solution that predictions and inference use. It has no value for each row.</summary>
/// <remarks>
/// A fit in memory and a fit from a file both read this state, so they give the same bits. A fit in memory shares the
/// arrays of its solution, because each matrix can be large. Nothing changes them after the solve.
/// </remarks>
/// <param name="Observations">The number of training rows.</param>
/// <param name="ResidualNorm">The normalized residual norm, which can lie outside the range of a double.</param>
/// <param name="Coefficients">The rounded estimates in schema order.</param>
/// <param name="Covariance">The coefficient covariance, all NaN for a saturated fit.</param>
/// <param name="LogLikelihood">The maximized log likelihood, infinite for a perfect fit.</param>
/// <param name="Slopes">The solver's state, or null for a design with only an intercept.</param>
internal sealed record GaussianState(int Observations, Scaled ResidualNorm, ReadOnlyMemory<double> Coefficients,
    ReadOnlyMemory<double> Covariance, double LogLikelihood, GaussianSlopes? Slopes)
{
    public int DegreesOfFreedom => Observations - Coefficients.Length;

    // The same formulas as LeastSquaresResult, which needs the observations.
    public double LogResidualNorm => LogOf(ResidualNorm);

    public double ResidualStandardDeviation => DegreesOfFreedom > 0
        ? Math.ScaleB(ResidualNorm.Value / Math.Sqrt(DegreesOfFreedom), ResidualNorm.Exponent) : double.NaN;

    public double ResidualVariance => ResidualStandardDeviation * ResidualStandardDeviation;

    public double ResidualSumOfSquares => ResidualNorm.Restore() * ResidualNorm.Restore();

    public double InterceptStandardError => ResidualStandardDeviation / Math.Sqrt(Observations);

    public static GaussianState From(LeastSquaresResult solution)
    {
        var norm = solution.ScaledResidualNorm;
        var n = solution.ObservationCount;
        var logLikelihood = -0.5 * n * (Math.Log(2 * Math.PI) + 1 + 2 * LogOf(norm) - Math.Log(n));
        if (solution is MultipleLinearRegressionResult model)
        {
            return new GaussianState(n, norm, model.CoefficientMemory, model.CovarianceMemory, logLikelihood,
                new GaussianSlopes(model.Predictor, model.CovarianceFactor, model.StandardErrorMemory,
                    model.StatisticMemory, model.RSquared, model.FStatistic));
        }

        var state = new GaussianState(n, norm, solution.CoefficientMemory, default, logLikelihood, null);
        var error = state.InterceptStandardError;
        return state with { Covariance = new[] { error * error } };
    }

    /// <summary>Whether rounding could change a t statistic by more than about 0.01, or 1% of a larger one, because the
    /// terms of the fitted values nearly cancel.</summary>
    /// <remarks>
    /// <para>
    /// Rounding in a coefficient β_j moves the fitted values by a small part of its term X_j β_j. In units of the residual
    /// standard deviation, the length of that movement limits the change in any t statistic. The solver leaves errors of
    /// about the same size in the residuals. A steep trend whose predictor is far from zero has such terms, unless the
    /// design has an intercept. The solver then measures each predictor from an origin of its own.
    /// </para>
    /// <para>
    /// The terms can also be large because the fitted values are. The response is then too large for a double to hold
    /// much of its own noise. No origin of a predictor helps with that, so this looks for terms that nearly cancel. The
    /// lengths of m terms at right angles add up to at most √m times the length of the fitted values.
    /// </para>
    /// </remarks>
    public bool LosesDigits()
    {
        // An exact fit has infinite statistics by convention. A single term cannot cancel.
        var first = Slopes is { Predictor.HasIntercept: true } ? 1 : 0;
        var count = Coefficients.Length - first;
        if (Slopes is null || DegreesOfFreedom == 0 || ResidualNorm.Value == 0 || count < 2)
        {
            return false;
        }

        // The standard error is the length of row j of the factor, in units of the residual standard deviation and the
        // scale of the predictor. So the t statistic times that length is the coefficient in the same units.
        const double Limit = 0.01 * (1L << 53);
        var p = Coefficients.Length;
        var factor = Slopes.Factor.Span;
        var weights = new double[p];
        var sum = 0.0;
        for (var j = first; j < p; j++)
        {
            weights[j] = Math.Abs(Slopes.Statistics.Span[j]) * TensorPrimitives.Norm<double>(factor.Slice(j * p, p));
            sum += weights[j];
        }

        // The solver scales each column to values below two, which limits its length. That settles nearly every fit.
        if (sum * 2 * Math.Sqrt(Observations) <= Limit)
        {
            return false;
        }

        // The saved state has no rows. But the factor is R⁻¹ for a design with X = Q R, so column j of its inverse is as
        // long as column j of the design.
        var inverse = new double[factor.Length];
        for (var j = 0; j < p; j++)
        {
            inverse[j * p + j] = 1;
        }

        LuFactorization.Create(new ReadOnlyTensorSpan<double>(factor, [p, p])).SolveMany(
            new ReadOnlyTensorSpan<double>(inverse, [p, p]), new TensorSpan<double>(inverse, [p, p]));
        var intercept = new double[p];
        var column = new double[p];
        if (first > 0)
        {
            CopyColumn(0, intercept);
            TensorPrimitives.Divide(intercept, TensorPrimitives.Norm<double>(intercept), intercept);
        }

        var terms = 0.0;
        for (var j = first; j < p; j++)
        {
            // With an intercept, count only how a predictor differs from its mean.
            CopyColumn(j, column);
            TensorPrimitives.MultiplyAdd(intercept, -TensorPrimitives.Dot<double>(intercept, column), column, column);
            terms += weights[j] * TensorPrimitives.Norm<double>(column);
        }

        // The F statistic is the squared length of the fitted values divided by the number of terms, in the same units.
        return terms > Limit && terms > 4 * count * Math.Sqrt(Slopes.FStatistic);

        void CopyColumn(int index, double[] destination)
        {
            for (var i = 0; i < p; i++)
            {
                destination[i] = inverse[i * p + index];
            }
        }
    }

    private static double LogOf(Scaled norm) => Math.Log(norm.Value) + norm.Exponent * Math.Log(2);
}

/// <summary>The state of a least-squares fit with at least one column that is not an intercept.</summary>
/// <param name="Predictor">The scaled weights. The rounded coefficients are a summary of them.</param>
/// <param name="Factor">The covariance factor in the solver's coordinates, empty for a saturated fit.</param>
/// <param name="StandardErrors">The standard error of each coefficient.</param>
/// <param name="Statistics">The t statistic of each coefficient against zero.</param>
/// <param name="RSquared">The coefficient of determination.</param>
/// <param name="FStatistic">The joint F statistic of all slopes.</param>
internal sealed record GaussianSlopes(MultipleLinearRegressionPredictor Predictor, ReadOnlyMemory<double> Factor,
    ReadOnlyMemory<double> StandardErrors, ReadOnlyMemory<double> Statistics, double RSquared, double FStatistic);
