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
    /// <summary>Gets the requested likelihood criterion.</summary>
    [JsonRequired]
    public MixedModelMethod Method { get; init; }
    /// <summary>Gets the outer iteration budget, shared by restarts.</summary>
    /// <remarks>A Gaussian fit can search from several points. Each of them has this budget.</remarks>
    [JsonRequired]
    public int MaxIterations { get; init; } = 300;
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
    /// <summary>Gets the initial count fit settings, or null for defaults. Leave this null for Gaussian fits.</summary>
    [JsonRequired]
    public CountFitOptions? Preliminary { get; init; }
}
