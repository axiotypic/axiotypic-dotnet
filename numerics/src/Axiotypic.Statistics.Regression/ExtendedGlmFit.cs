// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The estimates of a <see cref="GlmSpec"/>, with their dispersion, covariance and fitted means.</summary>
/// <remarks>
/// <para>
/// Three properties are null if the fit cannot support them. <see cref="Dispersion"/> is null if no degrees of freedom are
/// left to estimate it. <see cref="LogLikelihood"/> is null if counts have precisions, which name no probability distribution.
/// <see cref="Ordinary"/> is null if the model has weights, because the tests, intervals, diagnostics and saved files of a
/// <see cref="RegressionFit"/> do not allow for them.
/// </para>
/// <para>
/// Rounding can leave a tiny positive deviance where the exact one is zero, for example if a Gaussian model with weights
/// has a separate mean for each row. Then the dispersion and the covariance are only rounding too.
/// </para>
/// </remarks>
public sealed class ExtendedGlmFit
{
    private readonly WeightedSolution? _weighted;

    internal ExtendedGlmFit(GlmSpec specification, RegressionFit ordinary)
    {
        Specification = specification;
        Ordinary = ordinary;
        Coefficients = ordinary.Coefficients;
        ObservationCount = ordinary.ObservationCount;
        Iterations = ordinary.Iterations;
        Deviance = ordinary.Deviance;
        LogLikelihood = ordinary.LogLikelihood;
        Dispersion = ordinary is not GaussianFit gaussian ? 1 : gaussian.HasResidualVariance ? gaussian.ResidualVariance : null;
    }

    internal ExtendedGlmFit(GlmSpec specification, WeightedSolution weighted)
    {
        _weighted = weighted;
        Specification = specification;
        Coefficients = specification.Design.Schema.BindCoefficients(weighted.Coefficients);
        ObservationCount = weighted.Observations;
        Iterations = weighted.Iterations;
        Deviance = weighted.Deviance;
        LogLikelihood = weighted.LogLikelihood;
        Dispersion = weighted.Dispersion;
    }

    /// <summary>Gets the model that was fitted.</summary>
    public GlmSpec Specification { get; }

    /// <summary>Gets the fit from <see cref="GeneralizedLinearModel"/>, or null if the model has weights.</summary>
    /// <remarks>
    /// A model without weights is an ordinary one, so <see cref="Glm"/> passes it on unchanged. Use this fit for tests,
    /// intervals, diagnostics and files. Every other property of this class agrees with it exactly.
    /// </remarks>
    public RegressionFit? Ordinary { get; }

    /// <summary>Gets the columns, category levels and transformations to reuse for new rows.</summary>
    public DesignSchema Schema => Specification.Design.Schema;

    /// <summary>Gets the estimated coefficients in schema order.</summary>
    public CoefficientVector Coefficients { get; }

    /// <summary>Gets the number of independent columns of the design, which is all of them.</summary>
    public int Rank => Coefficients.Length;

    /// <summary>Gets the number of observations, which is the sum of the frequencies, or the number of rows if there are none.</summary>
    /// <remarks>A precision does not change it. A grouped binomial row is one observation, whatever its number of trials.</remarks>
    public long ObservationCount { get; }

    /// <summary>Gets the number of observations less the rank.</summary>
    public long DegreesOfFreedom => ObservationCount - Rank;

    /// <summary>Gets the factor that multiplies the variance law, or null if it cannot be estimated.</summary>
    /// <remarks>
    /// It is 1 for binomial and Poisson models, which fix it. For a Gaussian model it is the deviance divided by the degrees
    /// of freedom, which estimates the variance of an observation with a precision of one. It is null if there are none.
    /// </remarks>
    public double? Dispersion { get; }

    /// <summary>Gets the estimated coefficient covariance in schema order.</summary>
    /// <remarks>
    /// The square root of entry [i, i] is the standard error of coefficient i. If you multiply every precision by the same
    /// number, a Gaussian model has the same covariance, because the dispersion changes to match. The dispersion of a count
    /// model is fixed, so its covariance is divided by that number.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><see cref="Dispersion"/> is null.</exception>
    public ReadOnlyTensorSpan<double> Covariance => Dispersion is null
        ? throw new InvalidOperationException("No degrees of freedom are left to estimate the dispersion.")
        : _weighted is null ? Ordinary!.Covariance : new(_weighted.Covariance, [Rank, Rank]);

    /// <summary>Gets the fitted mean of each design row, with any offset. For binomial data it is a probability per trial.</summary>
    /// <remarks>
    /// A row with a frequency of zero has no part in the estimates. Its fitted mean comes from the rounded coefficients, as in
    /// <see cref="PredictMean"/>. If it is too large for a double, it is infinite here, but <see cref="PredictMean"/> throws.
    /// </remarks>
    public ReadOnlySpan<double> FittedValues => _weighted is null ? Ordinary!.FittedValues : _weighted.Means;

    /// <summary>Gets the observed response minus the fitted mean of each design row, without its weight.</summary>
    /// <remarks>
    /// A binomial response is a proportion. It is NaN for a row with no trials, which needs a frequency of zero. The residual of
    /// a row with a frequency of zero can also be infinite, for example if its fitted mean is.
    /// </remarks>
    public ReadOnlySpan<double> Residuals => _weighted is null ? Ordinary!.Residuals : _weighted.Residuals;

    /// <summary>Gets the residual deviance before division by the dispersion.</summary>
    /// <remarks>
    /// Each row adds its frequency times its precision times its unit deviance. For a Gaussian model the unit deviance is the
    /// squared residual. For counts it is twice the log likelihood lost relative to a mean equal to the observation.
    /// </remarks>
    public double Deviance { get; }

    /// <summary>Gets the maximized log likelihood with its constants, or null if the model has none.</summary>
    /// <remarks>
    /// A precision changes the variance of a count but does not say which probability distribution the count has. So a count
    /// model with precisions has no likelihood, and you cannot compare it with another by a likelihood ratio, AIC or BIC. A
    /// Gaussian model with precisions has one. Its variance is the deviance divided by the number of observations. A perfect
    /// Gaussian fit gives positive infinity.
    /// </remarks>
    public double? LogLikelihood { get; }

    /// <summary>Gets the number of solver steps. A Gaussian model without weights, or with only an intercept, needs none.</summary>
    public int Iterations { get; }

    /// <summary>Predicts the mean of one observation for each new row. It is a probability per trial for binomial data.</summary>
    /// <remarks>
    /// Weighted models and count models use the rounded coefficients. Predictors close together for their size, such as
    /// clock ticks, can then lose digits. If the model has an intercept, subtract the first value of such a predictor
    /// before fitting. <see cref="FittedValues"/> avoids this loss for rows with observations.
    /// </remarks>
    /// <param name="rows">New rows, encoded with <see cref="Schema"/>.</param>
    /// <param name="offset">One offset per row of the same kind as in the model, or null if it has none.</param>
    /// <returns>Means in row order. A missing predictor gives NaN for that row.</returns>
    /// <exception cref="ArgumentException">The schema, offset kind or offset length does not match.</exception>
    /// <exception cref="OverflowException">A predictor or a mean overflows for a row with complete inputs.</exception>
    public double[] PredictMean(DesignMatrix rows, Offset? offset = null) =>
        Ordinary?.PredictMean(rows, offset) ?? Specification.Regression.PredictMean(rows, Coefficients, offset);
}
