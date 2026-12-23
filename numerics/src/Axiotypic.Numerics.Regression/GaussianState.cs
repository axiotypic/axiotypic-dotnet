// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Scaled = Axiotypic.Numerics.LeastSquares.Scaled;

namespace Axiotypic.Numerics.Regression;

/// <summary>The part of a least-squares solution that predictions and inference use. It has no value for each row.</summary>
/// <remarks>A fit in memory and a fit from a file both read this state, so they give the same bits.</remarks>
/// <param name="Observations">The number of training rows.</param>
/// <param name="ResidualNorm">The normalized residual norm, which can lie outside the range of a double.</param>
/// <param name="Coefficients">The rounded estimates in schema order.</param>
/// <param name="Covariance">The coefficient covariance, all NaN for a saturated fit.</param>
/// <param name="LogLikelihood">The maximized log likelihood, infinite for a perfect fit.</param>
/// <param name="Slopes">The solver's state, or null for a design with only an intercept.</param>
internal sealed record GaussianState(int Observations, Scaled ResidualNorm, double[] Coefficients, double[] Covariance,
    double LogLikelihood, GaussianSlopes? Slopes)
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
        var state = new GaussianState(n, norm, solution.Coefficients.ToArray(), [], logLikelihood, null);
        if (solution is not MultipleLinearRegressionResult model)
        {
            var error = state.InterceptStandardError;
            return state with { Covariance = [error * error] };
        }

        return state with
        {
            Covariance = model.Covariance.ToArray(),
            Slopes = new GaussianSlopes(model.Predictor, model.CovarianceFactor.ToArray(), model.StandardErrors.ToArray(),
                new(() => [.. Enumerable.Range(0, model.Rank).Select(index => model.GetCoefficientTest(index).Statistic)]),
                model.RSquared, model.FStatistic),
        };
    }

    private static double LogOf(Scaled norm) => Math.Log(norm.Value) + norm.Exponent * Math.Log(2);
}

/// <summary>The state of a least-squares fit with at least one column that is not an intercept.</summary>
/// <param name="Predictor">The scaled weights. The rounded coefficients are a summary of them.</param>
/// <param name="Factor">The covariance factor in the solver's coordinates, empty for a saturated fit.</param>
/// <param name="StandardErrors">The standard error of each coefficient.</param>
/// <param name="Statistics">The t statistic of each coefficient against zero. The solver gives each one with its
/// p-value, so a bootstrap refit does not ask for them.</param>
/// <param name="RSquared">The coefficient of determination.</param>
/// <param name="FStatistic">The joint F statistic of all slopes.</param>
internal sealed record GaussianSlopes(MultipleLinearRegressionPredictor Predictor, double[] Factor,
    double[] StandardErrors, Lazy<double[]> Statistics, double RSquared, double FStatistic);
