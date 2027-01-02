// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Statistics.Regression;

/// <summary>Controls for a mixed fit, including its preliminary population fit.</summary>
/// <remarks>
/// The solver first fits a model without group deviations. The outer search then estimates how much
/// the groups vary. Use the overload that accepts these options to keep a record of both stages.
/// </remarks>
public sealed record MixedFitOptions
{
    internal const int DefaultIterations = 1000;

    /// <summary>Gets the requested likelihood criterion.</summary>
    [JsonRequired]
    public MixedModelMethod Method { get; init; }
    /// <summary>Gets the outer iteration budget for one attempt, including its restarts. The default is 1,000.</summary>
    /// <remarks>
    /// A Gaussian fit can make several attempts, and so can any fit with <see cref="UseSeveralStarts"/>. If a fit returns
    /// <see cref="NotConverged"/> after this many iterations, try a higher limit.
    /// </remarks>
    [JsonRequired]
    public int MaxIterations { get; init; } = DefaultIterations;
    /// <summary>Gets the positive finite search tolerance. It defaults to 1e-6 and is capped at 0.2.</summary>
    [JsonRequired]
    public double Tolerance { get; init; } = 1e-6;
    /// <summary>Gets the requested elimination strategy.</summary>
    [JsonRequired]
    public MixedModelFactorization Factorization { get; init; }
    /// <summary>Gets the requested number of nodes per group for adaptive quadrature, from 1 through 256.</summary>
    [JsonRequired]
    public int QuadratureOrder { get; init; } = 25;
    /// <summary>Gets the requested formula for the covariance of the coefficients.</summary>
    /// <remarks>
    /// <see cref="MixedCovarianceMethod.KnownVariances"/> saves time for counts if you only compare likelihoods. A bootstrap
    /// refit needs no covariance, so it does not use this setting. <see cref="FitRecord.Load"/> checks that a record has it.
    /// </remarks>
    public MixedCovarianceMethod CovarianceMethod { get; init; }
    /// <summary>Gets whether to search from several starting points in every fit. The default is false.</summary>
    /// <remarks>
    /// <para>
    /// A likelihood can have several maxima, and one search can stop at a lower one. For counts, this happens most often if a
    /// slope varies between groups. With this setting, the solver also starts from other sizes of the group deviations. A Gaussian
    /// fit also starts from strong correlations between them. If two or more columns vary, it also evaluates the likelihood at
    /// 20 or 100 other points and starts from the best 10. The solver keeps the result of the usual start unless the log
    /// likelihood of another is more than 0.01 higher. A fit then takes several times as long, and a Gaussian fit of many rows up
    /// to about 30 times as long. Without this setting, only a Gaussian fit searches again, and only if its residuals or a few
    /// other points suggest a higher maximum.
    /// </para>
    /// <para>
    /// If a group has only zeros or only successes, the approximations for counts can be too high where the group deviations are
    /// very large. A higher likelihood is then no proof of a better fit. This is common with yes/no data.
    /// </para>
    /// <para>
    /// <see cref="FitRecord.Save"/> does not write this setting, so it is false in a record from <see cref="FitRecord.Load"/>.
    /// </para>
    /// </remarks>
    [JsonIgnore]
    public bool UseSeveralStarts { get; init; }
    /// <summary>Gets the initial count fit settings, or null for defaults. Leave this null for Gaussian fits.</summary>
    [JsonRequired]
    public CountFitOptions? Preliminary { get; init; }
}
