// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>The estimates of a <see cref="GlmSpec"/>, with their dispersion, covariance and fitted means.</summary>
/// <remarks>
/// <para>
/// Three properties are null if the fit cannot support them. <see cref="Dispersion"/> is null if no degrees of freedom are
/// left to estimate it. <see cref="LogLikelihood"/> is null for a quasi model and if counts have precisions, because they name
/// no probability distribution. <see cref="Ordinary"/> is null if the model has weights or is not one of the three models of
/// <see cref="GeneralizedLinearModel"/>, because the tests, intervals, diagnostics and saved files of a
/// <see cref="RegressionFit"/> do not allow for that.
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

    /// <summary>Gets the fit from <see cref="GeneralizedLinearModel"/>, or null if that class cannot fit the model.</summary>
    /// <remarks>
    /// <see cref="Glm"/> passes a model on unchanged if it has no weights and has the link and the variance law of a
    /// <see cref="RegressionSpec"/>. Use this fit for tests, intervals, diagnostics and files. Every other property of this
    /// class agrees with it exactly.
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
    /// This is the dispersion of <see cref="Covariance"/>. Use <see cref="WithDispersion"/> for another one.
    /// It is <see cref="GlmSpec.KnownDispersion"/> if the model has one, which is 1. For a Gaussian model it is the deviance
    /// divided by the degrees of freedom, which estimates the variance of an observation with a precision of one. A gamma or
    /// quasi model uses the squared residuals, each divided by the variance law and multiplied by its weights, instead of the
    /// deviance. The deviance of a gamma model depends much more on rounding in observations near zero. The property is null
    /// if there are no degrees of freedom.
    /// </remarks>
    public double? Dispersion { get; }

    /// <summary>Gets the estimated coefficient covariance in schema order.</summary>
    /// <remarks>
    /// The square root of entry [i, i] is the standard error of coefficient i. If you multiply every precision by the same
    /// number, a model with an estimated dispersion has the same covariance, because the dispersion changes to match. If the
    /// dispersion is fixed, the covariance is divided by that number.
    /// </remarks>
    /// <exception cref="InvalidOperationException"><see cref="Dispersion"/> is null.</exception>
    public ReadOnlyTensorSpan<double> Covariance => Dispersion is null
        ? throw new InvalidOperationException("No degrees of freedom are left to estimate the dispersion.")
        : _weighted is null ? Ordinary!.Covariance : new(_weighted.Covariance, [Rank, Rank]);

    /// <summary>Gets the fitted mean of each design row, with any offset. For binomial data it is a probability per trial.</summary>
    /// <remarks>
    /// A row with a frequency of zero has no part in the estimates. Its fitted mean comes from the rounded coefficients, as in
    /// <see cref="PredictMean"/>. If it is too large for a double, it is infinite here. If the link gives the row no possible
    /// mean, it is NaN here. <see cref="PredictMean"/> throws for both.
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
    /// squared residual. For counts it is twice the log likelihood lost relative to a mean equal to the observation, and for
    /// gamma data that loss divided by the shape. It is NaN for a variance law without
    /// <see cref="VarianceLaw.HasUnitDeviance"/>.
    /// </remarks>
    public double Deviance { get; }

    /// <summary>Gets the maximized log likelihood with its constants, or null if the model has none.</summary>
    /// <remarks>
    /// <para>
    /// A precision changes the variance of a count but does not say which probability distribution the count has. So a count
    /// model with precisions has no likelihood, and you cannot compare it with another by a likelihood ratio, AIC or BIC. A
    /// Gaussian model with precisions has one. Its variance is the deviance divided by the number of observations. A perfect
    /// Gaussian fit gives positive infinity.
    /// </para>
    /// <para>
    /// A gamma model uses the shape with the largest likelihood for these means, not one divided by <see cref="Dispersion"/>. An
    /// exponential model has a shape of one. A quasi model has no likelihood.
    /// </para>
    /// </remarks>
    public double? LogLikelihood { get; }

    /// <summary>Gets the number of solver steps. A Gaussian model without weights, or with only an intercept, needs none.</summary>
    public int Iterations { get; }

    /// <summary>Gets the sum of the squared residuals, each times its weights and divided by the variance law at its mean.</summary>
    /// <remarks>
    /// Divided by <see cref="DegreesOfFreedom"/>, it estimates the dispersion. See <see cref="Dispersion.Pearson"/>. For a
    /// Gaussian model it equals the <see cref="Deviance"/>.
    /// </remarks>
    public double PearsonStatistic => _weighted?.PearsonStatistic ?? Ordinary switch
    {
        CountFit counts => PinnedPrimitives.Dot(counts.PearsonResiduals, counts.PearsonResiduals),
        _ => Deviance,
    };

    /// <summary>Gets the standard errors, tests and intervals of this fit for another choice of the dispersion.</summary>
    /// <remarks>
    /// Use <see cref="Dispersion.Pearson"/> if counts vary more than a binomial or Poisson model allows. The model then assumes
    /// only a mean and a variance, so <see cref="LogLikelihood"/> no longer applies. The fit does not change.
    /// </remarks>
    /// <param name="dispersion">A known dispersion, or how to estimate it.</param>
    /// <exception cref="InvalidOperationException">The dispersion cannot be estimated. There are no degrees of freedom, the means
    /// equal the observations apart from rounding, or the variance law has no deviance for
    /// <see cref="Dispersion.Deviance"/>. Or rounding could change the tests of a Gaussian model.</exception>
    /// <exception cref="OverflowException">The estimated dispersion is too large for a double.</exception>
    public ScaledInference WithDispersion(Dispersion dispersion)
    {
        ArgumentNullException.ThrowIfNull(dispersion);
        return new ScaledInference(this, dispersion);
    }

    /// <summary>Gets a square matrix B, for which B Bᵀ is the covariance of the coefficients for a dispersion of one.</summary>
    internal ReadOnlyMemory<double> GetUnitFactor()
    {
        if (_weighted is not null)
        {
            return _weighted.UnitFactor;
        }

        // An ordinary Gaussian fit has a factor only for its own estimate of the variance, which can be zero.
        return Ordinary is CountFit counts ? counts.State.Factor
            : WeightedGlm.Fit(Specification, null, default).GetFitOrThrow().UnitFactor;
    }

    /// <summary>Gets the root of the frequency times the precision times the number of trials of a row.</summary>
    internal double GetRootWeight(int row)
    {
        var root = Specification.Response is BinomialResponse binomial ? Math.Sqrt(binomial.Trials[row]) : 1;
        if (Specification.Weights is not { } weights)
        {
            return root;
        }

        root *= weights.Frequencies.IsEmpty ? 1 : Math.Sqrt(weights.Frequencies[row]);
        return root * (weights.Precisions.IsEmpty ? 1 : Math.Sqrt(weights.Precisions[row]));
    }

    /// <summary>Predicts the mean of one observation for each new row. It is a probability per trial for binomial data.</summary>
    /// <remarks>
    /// Predictions use the rounded coefficients except in ordinary unweighted Gaussian fits with slopes. Predictors
    /// close together for their size, such as clock ticks, can then lose digits. If the model has an intercept, subtract
    /// the first value of such a predictor before fitting. <see cref="FittedValues"/> avoids this loss for observed rows.
    /// </remarks>
    /// <param name="rows">New rows, encoded with <see cref="Schema"/>.</param>
    /// <param name="offset">One offset per row of the same kind as in the model, or null if it has none.</param>
    /// <returns>Means in row order. A missing predictor gives NaN for that row.</returns>
    /// <exception cref="ArgumentException">The schema, offset kind or offset length does not match.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The link or the variance law gives a row with complete inputs no possible
    /// mean. For example, <see cref="MeanLink.Identity"/> can give a gamma model a negative one.</exception>
    /// <exception cref="OverflowException">A predictor or a mean overflows for a row with complete inputs.</exception>
    public double[] PredictMean(DesignMatrix rows, Offset? offset = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return Ordinary is not null ? Ordinary.PredictMean(rows, offset)
            : Specification.Kind == GlmKind.Ordinary ? Specification.Regression.PredictMean(rows, Coefficients, offset)
            : PredictGeneral(rows, offset);
    }

    private double[] PredictGeneral(DesignMatrix rows, Offset? offset)
    {
        RegressionSpec.ValidateRows(Schema, Specification.Offset?.IsLogExposure, rows, offset);
        var means = new double[rows.RowCount];
        for (var i = 0; i < means.Length; i++)
        {
            var row = rows.RowSpan(i);
            var known = offset is null ? 0 : offset.Values[i];
            if (row.Contains(double.NaN) || double.IsNaN(known))
            {
                means[i] = double.NaN;
                continue;
            }

            var predictor = NumericInput.Dot(row, Coefficients.AsReadOnlySpan()) + known;
            if (!double.IsFinite(predictor))
            {
                throw new OverflowException($"The predictor overflowed at row {i}.");
            }

            means[i] = GlmRows.GetMean(Specification, predictor);
            if (double.IsNaN(means[i]))
            {
                throw new ArgumentOutOfRangeException(nameof(rows), predictor, $"The linear predictor of row {i} has no mean " +
                    $"that the {Specification.Link} link and the {Specification.Variance} variance law allow.");
            }

            if (double.IsInfinity(means[i]))
            {
                throw new OverflowException($"The mean overflowed at row {i}.");
            }
        }

        return means;
    }
}
