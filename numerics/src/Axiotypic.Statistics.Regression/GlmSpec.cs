// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>A generalized linear model with a named link, a named variance law and optional weights for the rows.</summary>
/// <remarks>
/// <para>
/// A <see cref="RegressionSpec"/> has the design, response, link and offset of a Gaussian, binomial or Poisson model. This
/// specification adds what that one cannot hold, which is how often each row was observed and how precise it is. It has the
/// same three combinations of response, link and variance:
/// </para>
/// <list type="bullet">
/// <item><description>Gaussian data, <see cref="MeanLink.Identity"/> and <see cref="VarianceLaw.Constant"/>.</description></item>
/// <item><description>Binomial data, <see cref="MeanLink.Logit"/> and <see cref="VarianceLaw.Binomial"/>.</description></item>
/// <item><description>Poisson data, <see cref="MeanLink.Log"/> and <see cref="VarianceLaw.Poisson"/>.</description></item>
/// </list>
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
    private GlmSpec(RegressionSpec regression, MeanLink link, VarianceLaw variance, ObservationWeights? weights)
    {
        if (weights is not null && weights.Count != regression.Design.RowCount)
        {
            throw new ArgumentException("Supply one weight per design row.", nameof(weights));
        }

        Regression = regression;
        Link = link;
        Variance = variance;
        Weights = weights;
        Missing = weights is null ? regression.Missing
            : regression.Missing.Concat(weights.Missing).Distinct().ToImmutableArray();
    }

    /// <summary>Binds observations to their design, link, variance law and optional offset and weights.</summary>
    /// <param name="design">The predictors, with one row per response.</param>
    /// <param name="response">The observations, with the numbers of trials for binomial data.</param>
    /// <param name="link">The link from the mean to the linear predictor.</param>
    /// <param name="variance">The law that relates the variance to the mean.</param>
    /// <param name="offset">Known contributions to the linear predictor, or a log exposure for Poisson data.</param>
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
        var (canonical, expectedLink, expectedVariance) = Describe(response);
        if (link != expectedLink)
        {
            throw new ArgumentException($"Use the {expectedLink} link for {response.Family} data.", nameof(link));
        }

        if (variance != expectedVariance)
        {
            throw new ArgumentException($"Use the {expectedVariance} variance law for {response.Family} data.",
                nameof(variance));
        }

        return new GlmSpec(new RegressionSpec(design, response, canonical, offset), link, variance, weights);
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
        return new GlmSpec(regression, link, variance, weights);
    }

    // The ordinary model. A fit without weights uses this object itself, so that comparisons with other fits of it still work.
    internal RegressionSpec Regression { get; }

    /// <summary>Gets the predictors in observation order.</summary>
    public DesignMatrix Design => Regression.Design;
    /// <summary>Gets the observations, with the numbers of trials for binomial data.</summary>
    public Response Response => Regression.Response;
    /// <summary>Gets the link from the mean to the linear predictor.</summary>
    public MeanLink Link { get; }
    /// <summary>Gets the law that relates the variance to the mean.</summary>
    public VarianceLaw Variance { get; }
    /// <summary>Gets the known contributions to the linear predictor, if any.</summary>
    public Offset? Offset => Regression.Offset;
    /// <summary>Gets the frequencies and precisions, or null for the ordinary model.</summary>
    public ObservationWeights? Weights { get; }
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
