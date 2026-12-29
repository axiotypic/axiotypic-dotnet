// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json.Serialization;

namespace Axiotypic.Statistics.Regression;

/// <summary>Controls for a mixed fit, including its preliminary population fit.</summary>
public sealed record MixedFitOptions
{
    /// <summary>Gets the requested likelihood criterion.</summary>
    [JsonRequired]
    public MixedModelMethod Method { get; init; }
    /// <summary>Gets the outer iteration budget, shared by restarts.</summary>
    [JsonRequired]
    public int MaxIterations { get; init; } = 300;
    /// <summary>Gets the requested projected gradient tolerance. The solver caps it at 0.2.</summary>
    [JsonRequired]
    public double Tolerance { get; init; } = 1e-6;
    /// <summary>Gets the requested elimination strategy.</summary>
    [JsonRequired]
    public MixedModelFactorization Factorization { get; init; }
    /// <summary>Gets the requested number of nodes per group for adaptive quadrature, from 1 through 256.</summary>
    [JsonRequired]
    public int QuadratureOrder { get; init; } = 25;
    /// <summary>Gets the preliminary count controls. Null requests defaults. Gaussian fits use least squares.</summary>
    [JsonRequired]
    public CountFitOptions? Preliminary { get; init; }
}
