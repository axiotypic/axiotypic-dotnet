// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>A generalized linear model with a named link, a named variance law and optional weights for the rows.</summary>
/// <remarks>
/// <para>
/// A <see cref="RegressionSpec"/> has the design, response, link and offset of a Gaussian, binomial or Poisson model. This
/// specification adds what that one cannot hold: another link or variance law, how often each row was observed and how
/// precise it is. <see cref="Create"/> accepts these models, which have a probability distribution:
/// </para>
/// <list type="bullet">
/// <item><description>Gaussian data, <see cref="MeanLink.Identity"/> and <see cref="VarianceLaw.Constant"/>.</description></item>
/// <item><description>Binomial data, <see cref="VarianceLaw.Binomial"/> and <see cref="MeanLink.Logit"/>,
/// <see cref="MeanLink.Probit"/> or <see cref="MeanLink.Cloglog"/>.</description></item>
/// <item><description>Poisson data, <see cref="MeanLink.Log"/> and <see cref="VarianceLaw.Poisson"/>.</description></item>
/// <item><description>Positive data with <see cref="VarianceLaw.Gamma"/>. See <see cref="Gamma"/> and
/// <see cref="Exponential"/>.</description></item>
/// </list>
/// <para>
/// <see cref="Quasi"/> accepts any link with any variance law. Such a model says nothing about the distribution except its
/// mean and variance, so it has no likelihood.
/// </para>
/// <para>
/// The numbers of trials belong to the response, and an exposure belongs to the offset. Neither is a weight. Fit the
/// specification with <see cref="Glm.Fit(GlmSpec)"/>.
/// </para>
/// </remarks>
/// <example>
/// Three observations of 2 and one of 6 have the mean (3 × 2 + 6) / 4 = 3.
/// <code language="csharp">
/// using Axiotypic.Statistics.Modeling;
/// using Axiotypic.Statistics.Regression;
///
/// var design = new DesignMatrixBuilder(2).Intercept().Build();
/// var spec = GlmSpec.Create(design, Response.Gaussian([2d, 6]), MeanLink.Identity, VarianceLaw.Constant,
///     weights: ObservationWeights.Frequency([3, 1]));
/// var fit = Glm.Fit(spec).GetFitOrThrow();
/// double mean = fit.Coefficients[0]; // 3
/// </code>
/// </example>
public sealed class GlmSpec
{
    private GlmSpec(RegressionSpec regression, MeanLink link, VarianceLaw variance, ObservationWeights? weights, GlmKind kind,
        Offset? offset)
    {
        if (weights is not null && weights.Count != regression.Design.RowCount)
        {
            throw new ArgumentException("Supply one weight per design row.", nameof(weights));
        }

        Regression = regression;
        Link = link;
        Variance = variance;
        Weights = weights;
        Kind = kind;
        Offset = offset;
        Missing = weights is null ? regression.Missing
            : regression.Missing.Concat(weights.Missing).Distinct().ToImmutableArray();
    }

    /// <summary>Binds observations to their design, link, variance law and optional offset and weights.</summary>
    /// <remarks><see cref="VarianceLaw.Gamma"/> gives the same model as <see cref="Gamma"/>, which estimates the shape.</remarks>
    /// <param name="design">The predictors, with one row per response.</param>
    /// <param name="response">The observations, with the numbers of trials for binomial data.</param>
    /// <param name="link">The link from the mean to the linear predictor.</param>
    /// <param name="variance">The law that relates the variance to the mean.</param>
    /// <param name="offset">Known contributions to the linear predictor, or a log exposure for a log or complementary log-log
    /// link.</param>
    /// <param name="weights">Frequencies, precisions or both. Null gives the ordinary model.</param>
    /// <exception cref="ArgumentException">
    /// The response, link and variance are not one of the supported combinations, the numbers of rows differ, or two inputs
    /// have the same name.
    /// </exception>
    public static GlmSpec Create(DesignMatrix design, Response response, MeanLink link, VarianceLaw variance,
        Offset? offset = null, ObservationWeights? weights = null)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(variance);
        if (response is GaussianResponse values && variance == VarianceLaw.Gamma)
        {
            return Gamma(design, values, link, offset, weights);
        }

        var (canonical, expectedLink, expectedVariance) = Describe(response);
        var isBinomial = response is BinomialResponse && (link == MeanLink.Probit || link == MeanLink.Cloglog);
        if (link != expectedLink && !isBinomial)
        {
            throw new ArgumentException($"Use the {expectedLink} link for {response.Family} data, or GlmSpec.Quasi.", nameof(link));
        }

        if (variance != expectedVariance)
        {
            throw new ArgumentException($"Use the {expectedVariance} variance law for {response.Family} data, or GlmSpec.Quasi.",
                nameof(variance));
        }

        return isBinomial ? CreateGeneral(design, response, link, variance, offset, weights, GlmKind.Binomial)
            : new GlmSpec(new RegressionSpec(design, response, canonical, offset), link, variance, weights, GlmKind.Ordinary, offset);
    }

    /// <summary>Describes positive data whose standard deviation is a fixed part of the mean.</summary>
    /// <remarks>
    /// <para>
    /// The shape of the gamma distribution is the same for every observation with a precision of one, and the fit estimates it.
    /// An observation with a precision of ω has ω times that shape, like a mean of ω observations. The dispersion is one
    /// divided by the shape.
    /// </para>
    /// <para>
    /// <see cref="MeanLink.Log"/> allows every coefficient. With <see cref="MeanLink.Identity"/> or
    /// <see cref="MeanLink.NegativeReciprocal"/>, only some coefficients give each row a positive mean, and a
    /// prediction for another row can fail.
    /// </para>
    /// </remarks>
    /// <param name="design">The predictors, with one row per response.</param>
    /// <param name="response">Positive observations. Create them with <see cref="Response.Gaussian(ReadOnlySpan{double})"/>,
    /// which holds any real-valued data. Its <see cref="Response.Family"/> has no effect here.</param>
    /// <param name="link">A link for positive means, including a custom one.</param>
    /// <param name="offset">Known contributions to the linear predictor, or a log exposure for the log link.</param>
    /// <param name="weights">Frequencies, precisions or both.</param>
    /// <exception cref="ArgumentException">An observation is not positive, the link is for probabilities, the functions of a
    /// custom link do not agree, the offset does not fit the link, the numbers of rows differ, or two inputs have the same
    /// name.</exception>
    /// <example>
    /// With only an intercept, the estimated mean is the mean of the data, (1 + 2 + 4 + 5) / 4 = 3.
    /// <code language="csharp">
    /// using System;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    ///
    /// var design = new DesignMatrixBuilder(4).Intercept().Build();
    /// var spec = GlmSpec.Gamma(design, Response.Gaussian([1d, 2, 4, 5]), MeanLink.Log);
    /// var fit = Glm.Fit(spec).GetFitOrThrow();
    /// double mean = Math.Exp(fit.Coefficients[0]); // 3
    /// double? dispersion = fit.Dispersion;         // (4 + 1 + 1 + 4) / 9 / 3 = 0.37
    /// </code>
    /// </example>
    public static GlmSpec Gamma(DesignMatrix design, GaussianResponse response, MeanLink link, Offset? offset = null,
        ObservationWeights? weights = null) => CreatePositive(design, response, link, offset, weights, GlmKind.Gamma);

    /// <summary>Describes waiting times with an exponential distribution, which is a gamma distribution with a shape of one.</summary>
    /// <remarks>
    /// The standard deviation equals the mean, so the dispersion is fixed at one. An observation with a precision of ω has the
    /// distribution of a mean of ω waiting times. Compare the fit with that of <see cref="Gamma"/> to check the assumption.
    /// </remarks>
    /// <inheritdoc cref="Gamma"/>
    public static GlmSpec Exponential(DesignMatrix design, GaussianResponse response, MeanLink link, Offset? offset = null,
        ObservationWeights? weights = null) => CreatePositive(design, response, link, offset, weights, GlmKind.Exponential);

    /// <summary>Describes data by a mean and a variance alone, with any link and any variance law.</summary>
    /// <remarks>
    /// <para>
    /// The fit solves the same equations as for a distribution with this link and this variance, and estimates the
    /// dispersion. For example, <see cref="VarianceLaw.Poisson"/> then allows counts that vary more than Poisson counts. The
    /// estimates of a <see cref="GeneralizedLinearModel"/> do not change, but the standard errors do.
    /// </para>
    /// <para>
    /// The variance of a row is the dispersion times the law, divided by its precision. For binomial data with another law than
    /// <see cref="VarianceLaw.Binomial"/>, the response is the proportion, and the law is the variance of one trial.
    /// </para>
    /// <para>
    /// If the best mean of a row is at the end of its range, such as a mean of zero with <see cref="MeanLink.Identity"/>, the
    /// fit fails with <see cref="ExtendedGlmError.NotConverged"/>.
    /// </para>
    /// See <see href="https://doi.org/10.1093/biomet/61.3.439">Wedderburn (1974)</see>.
    /// </remarks>
    /// <param name="design">The predictors, with one row per response.</param>
    /// <param name="response">The observations. Each must be within the limits of the variance law.</param>
    /// <param name="link">The link from the mean to the linear predictor.</param>
    /// <param name="variance">The law that relates the variance to the mean.</param>
    /// <param name="offset">Known contributions to the linear predictor, or a log exposure for a log or complementary log-log
    /// link.</param>
    /// <param name="weights">Frequencies, precisions or both.</param>
    /// <exception cref="ArgumentException">The variance law does not allow an observation, custom functions do not agree with
    /// each other, the offset does not fit the link, the numbers of rows differ, or two inputs have the same
    /// name.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A custom link or law has no value at a mean near the data.</exception>
    /// <example>
    /// The counts 1, 3, 6, 2 and 9 have a mean of 4.2, but they vary more than Poisson counts do.
    /// <code language="csharp">
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    ///
    /// var design = new DesignMatrixBuilder(5).Intercept().Build();
    /// var spec = GlmSpec.Quasi(design, Response.Poisson([1, 3, 6, 2, 9]), MeanLink.Log, VarianceLaw.Poisson);
    /// var fit = Glm.Fit(spec).GetFitOrThrow();
    /// double? dispersion = fit.Dispersion; // about 2.55, where Poisson counts have 1
    /// </code>
    /// </example>
    public static GlmSpec Quasi(DesignMatrix design, Response response, MeanLink link, VarianceLaw variance,
        Offset? offset = null, ObservationWeights? weights = null)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(variance);
        return CreateGeneral(design, response, link, variance, offset, weights, GlmKind.Quasi);
    }

    private static GlmSpec CreatePositive(DesignMatrix design, GaussianResponse response, MeanLink link, Offset? offset,
        ObservationWeights? weights, GlmKind kind)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(link);
        return double.IsFinite(link.MeanRange.Highest)
            ? throw new ArgumentException($"The {link} link is for probabilities. Use one for positive means.", nameof(link))
            : CreateGeneral(design, response, link, VarianceLaw.Gamma, offset, weights, kind);
    }

    // The regression holds the data, but its link is only the one that its response requires. GlmRows has the actual one.
    private static GlmSpec CreateGeneral(DesignMatrix design, Response response, MeanLink link, VarianceLaw variance,
        Offset? offset, ObservationWeights? weights, GlmKind kind)
    {
        var stored = offset;
        if (offset is { IsLogExposure: true })
        {
            if (link != MeanLink.Log && link != MeanLink.Cloglog)
            {
                throw new ArgumentException("An exposure requires the log or the complementary log-log link.", nameof(offset));
            }

            stored = Offset.Fixed(Series.Create(offset.Values, name: offset.Name));
        }

        var regression = new RegressionSpec(design, response, Describe(response).Canonical, stored);
        GlmRows.Validate(response, link, variance);
        return new GlmSpec(regression, link, variance, weights, kind, offset);
    }

    /// <summary>Adds weights to an existing specification, or converts it unchanged.</summary>
    /// <param name="regression">A Gaussian, binomial or Poisson model without varying coefficients.</param>
    /// <param name="weights">Frequencies, precisions or both. Null gives the ordinary model.</param>
    /// <exception cref="ArgumentException">A coefficient varies by group, or the numbers of rows differ.</exception>
    public static GlmSpec From(RegressionSpec regression, ObservationWeights? weights = null)
    {
        ArgumentNullException.ThrowIfNull(regression);
        if (regression.Varying.Count != 0)
        {
            throw new ArgumentException("Use a mixed-model solver for varying coefficients.", nameof(regression));
        }

        var (_, link, variance) = Describe(regression.Response);
        return new GlmSpec(regression, link, variance, weights, GlmKind.Ordinary, regression.Offset);
    }

    /// <summary>Removes a term and its columns, and keeps every other part of the model.</summary>
    /// <remarks>
    /// Use it to compare nested models with <see cref="ScaledInference.Compare"/>. Remove an interaction before a main effect
    /// that it uses. To remove another term, look it up in the schema of the new specification.
    /// </remarks>
    /// <param name="term">A term of this design.</param>
    /// <exception cref="ArgumentException">The term belongs to another schema, is the only one left, or a remaining
    /// interaction needs it.</exception>
    public GlmSpec Without(Term term) => new(Regression.Without(term), Link, Variance, Weights, Kind, Offset);

    // An ordinary fit without weights uses this object itself, so that comparisons with other fits of it still work. For the other
    // kinds it holds the data, but not the link or whether the offset is an exposure.
    internal RegressionSpec Regression { get; }

    internal GlmKind Kind { get; }

    /// <summary>Gets the predictors in observation order.</summary>
    public DesignMatrix Design => Regression.Design;
    /// <summary>Gets the observations, with the numbers of trials for binomial data.</summary>
    /// <remarks>For a gamma or exponential model this is a <see cref="GaussianResponse"/>, which holds any real-valued data.</remarks>
    public Response Response => Regression.Response;
    /// <summary>Gets the link from the mean to the linear predictor.</summary>
    public MeanLink Link { get; }
    /// <summary>Gets the law that relates the variance to the mean.</summary>
    public VarianceLaw Variance { get; }
    /// <summary>Gets the known contributions to the linear predictor, if any.</summary>
    public Offset? Offset { get; }
    /// <summary>Gets the frequencies and precisions, or null for the ordinary model.</summary>
    public ObservationWeights? Weights { get; }
    /// <summary>Whether the model has only a mean and a variance. Then it has no likelihood.</summary>
    public bool IsQuasi => Kind == GlmKind.Quasi;
    /// <summary>Gets the dispersion that the model assumes, or null if the fit estimates it.</summary>
    /// <remarks>
    /// It is one for a binomial, Poisson or exponential model. A Gaussian, gamma or quasi model has an unknown dispersion.
    /// </remarks>
    public double? KnownDispersion => Kind switch
    {
        GlmKind.Gamma or GlmKind.Quasi => null,
        GlmKind.Ordinary when Response is GaussianResponse => null,
        _ => 1,
    };
    /// <summary>Gets the missing values of the predictors, response, trials, offset and weights.</summary>
    /// <remarks>A row with a frequency of zero is not exempt. Nothing is dropped, so a fit reports every one of these.</remarks>
    public IReadOnlyList<MissingObservation> Missing { get; }

    private static (Link Canonical, MeanLink Link, VarianceLaw Variance) Describe(Response response) => response switch
    {
        GaussianResponse => (Modeling.Link.Identity, MeanLink.Identity, VarianceLaw.Constant),
        BinomialResponse => (Modeling.Link.Logit, MeanLink.Logit, VarianceLaw.Binomial),
        PoissonResponse => (Modeling.Link.Log, MeanLink.Log, VarianceLaw.Poisson),
    };
}
