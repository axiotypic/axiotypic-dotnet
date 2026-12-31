// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Fits a <see cref="GlmSpec"/>, which can give each row a frequency and a precision.</summary>
/// <remarks>
/// <para>
/// A model without weights goes to <see cref="GeneralizedLinearModel"/> unchanged and gives the same numbers. Use that class
/// directly if you never need weights.
/// </para>
/// <para>
/// Every other model uses iteratively reweighted least squares, which is also known as Fisher scoring. Each step solves a
/// least-squares problem in which row i has the weight <c>f ω (dμ/dη)² / V(μ)</c>. Here f is its frequency, ω its precision, μ
/// its mean, η its linear predictor and V the variance law. For grouped binomial data μ is the expected number of successes, so
/// the trials are in μ and V. See section 2.1 of
/// <see href="https://doi.org/10.2307/2344614">Nelder and Wedderburn (1972)</see>. The weight in a Gaussian model does not
/// depend on the mean, so there each further step only removes rounding.
/// </para>
/// <para>
/// With another link or variance law than those of <see cref="GeneralizedLinearModel"/>, a step uses the curvature of the
/// deviance instead of these weights where it is positive. That changes only the number of steps. The covariance always uses
/// the expected information, which is the sum of the weights times the products of the predictors. With the logit link for
/// binomial data and the log link for Poisson data, it equals the curvature of the log likelihood. With another link the two
/// differ for one data set, but they agree on average.
/// </para>
/// </remarks>
public static class Glm
{
    /// <summary>Fits the model with the default solver settings.</summary>
    /// <param name="spec">The model.</param>
    /// <returns>A fit, or the reason why there is none. Missing values give a failure.</returns>
    /// <remarks>
    /// <para>
    /// A row with a frequency of zero adds nothing to the estimates. The columns must be independent on the other rows. If the
    /// fitted mean of such a row is too large for a double, it is infinite, and the fit still succeeds.
    /// </para>
    /// <para>
    /// The limit is 50 steps for the models of <see cref="GeneralizedLinearModel"/> and 200 for the others. The likelihood of a
    /// gamma or exponential model with <see cref="MeanLink.Identity"/> can have more than one peak, and the fit finds one of
    /// them.
    /// </para>
    /// <para>
    /// Only the ratios between precisions matter to the coefficients. A coefficient can depend only on rows that are far less
    /// precise than the others. If their precision is below about 1e-24 of the largest, the standard errors lose digits.
    /// Below about 1e-30, rounding hides these rows and the result is <see cref="ExtendedGlmError.NotConverged"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">A binomial row with a positive frequency has no trials.</exception>
    /// <exception cref="OverflowException">A coefficient overflows, or the adjusted response or fitted mean of a row that has
    /// observations.</exception>
    /// <example>
    /// Two groups have means 2 and 5. The second is the mean of four measurements, so its precision is four times as large.
    /// The common mean is (1 × 2 + 4 × 5) / 5 = 4.4.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    ///
    /// var design = new DesignMatrixBuilder(2).Intercept().Build();
    /// var means = new RegressionSpec(design, Response.Gaussian([2d, 5]), Link.Identity);
    /// var spec = GlmSpec.From(means, ObservationWeights.Precision([1d, 4]));
    /// var fit = Glm.Fit(spec).GetFitOrThrow();
    /// double mean = fit.Coefficients[0];     // 4.4
    /// double? variance = fit.Dispersion;     // 1 × 2.4² + 4 × 0.6² = 7.2 for a precision of one
    /// </code>
    /// </example>
    public static ExtendedGlmResult Fit(GlmSpec spec) => FitCore(spec, null, CancellationToken.None);

    /// <summary>Fits a model that needs repeated steps, with the given solver settings.</summary>
    /// <param name="spec">Any model except a Gaussian one, which has a direct solution.</param>
    /// <param name="options">
    /// The iteration limit, the tolerance and an optional check of the columns. The tolerance applies to the change of each
    /// linear predictor. With <see cref="MeanLink.Identity"/>, <see cref="MeanLink.NegativeReciprocal"/> or a custom link, it is
    /// a part of the predictor, or of the standard deviation of the response if that is larger.
    /// </param>
    /// <param name="cancellationToken">Stops the fit between rows and solver steps.</param>
    /// <inheritdoc cref="Fit(GlmSpec)"/>
    /// <exception cref="ArgumentException">The model is Gaussian, or a binomial row with a positive frequency has no trials.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An option is outside its range.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public static ExtendedGlmResult Fit(GlmSpec spec, CountFitOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(options);
        if (spec is { Kind: GlmKind.Ordinary, Response: GaussianResponse })
        {
            throw new ArgumentException("A Gaussian model does not use these options.", nameof(spec));
        }

        options.Validate();
        return FitCore(spec, options, cancellationToken);
    }

    private static ExtendedGlmResult FitCore(GlmSpec spec, CountFitOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(spec);
        cancellationToken.ThrowIfCancellationRequested();
        if (spec is { Kind: GlmKind.Ordinary, Weights: null })
        {
            return ToResult(FitOrdinary(spec.Regression, options, cancellationToken), spec, fit => new(spec, fit));
        }

        var weighted = spec.Missing.Count != 0 ? new MissingData(spec.Missing)
            : WeightedGlm.Fit(spec, options, new(cancellationToken));
        return ToResult(weighted, spec, solution => new(spec, solution));
    }

    private static FitResult<RegressionFit> FitOrdinary(RegressionSpec spec, CountFitOptions? options,
        CancellationToken cancellationToken) => options is null
        ? GeneralizedLinearModel.Fit(spec, cancellationToken)
        : spec.Response is BinomialResponse
        ? GeneralizedLinearModel.FitBinomial(spec, options, cancellationToken).Result.Then<RegressionFit>(static fit => fit)
        : GeneralizedLinearModel.FitPoisson(spec, options, cancellationToken).Result.Then<RegressionFit>(static fit => fit);

    private static ExtendedGlmResult ToResult<TFit>(FitResult<TFit> result, GlmSpec spec, Func<TFit, ExtendedGlmFit> create)
        where TFit : class => result.Value is TFit fit
        ? new ExtendedGlmResult.Fitted(create(fit)) : ExtendedGlmResult.Failure.From(result, spec);
}
