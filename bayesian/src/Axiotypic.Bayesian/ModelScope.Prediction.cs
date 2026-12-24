// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Bayesian;

public sealed partial class ModelScope
{
    /// <summary>Declares prediction rows in this scope with any continuous distribution, without adding evidence.</summary>
    public void Outcome(string name, RealDistribution distribution, int count) =>
        _model.Outcome(Qualify(name), distribution, count);

    /// <summary>Declares beta-binomial prediction rows in this scope, without adding evidence.</summary>
    public void Outcome(string name, BetaBinomial distribution, ReadOnlySpan<int> trials) =>
        _model.Outcome(Qualify(name), distribution, trials);

    /// <summary>Declares binomial prediction rows in this scope, without adding evidence.</summary>
    public void Outcome(string name, BinomialLikelihood distribution, ReadOnlySpan<int> trials) =>
        _model.Outcome(Qualify(name), distribution, trials);

    /// <summary>Declares prediction rows in this scope from a training specification and new inputs.</summary>
    /// <remarks>
    /// Supply new trial counts only for binomial data and a scale only for Gaussian data.
    /// The fixed predictor uses the training schema and requires the same kind of offset as the original.
    /// </remarks>
    public void Outcome(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset = null, ReadOnlySpan<int> trials = default, Expr? standardDeviation = null) =>
        _model.Outcome(Qualify(name), spec, rows, coefficients, offset, trials, standardDeviation);

    /// <summary>Declares prediction rows in this scope, conditioned on fitted group effects for these rows.</summary>
    public void Outcome(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        ReadOnlySpan<GroupEffect> varying, Offset? offset = null, ReadOnlySpan<int> trials = default,
        Expr? standardDeviation = null) =>
        _model.Outcome(Qualify(name), spec, rows, coefficients, varying, offset, trials, standardDeviation);

    /// <summary>Declares an exact latent curve in this scope, with one standard normal per distinct input.</summary>
    /// <inheritdoc cref="Model.GaussianProcess(string, ReadOnlySpan{double}, Expr, Expr, GaussianProcessKernel, double)" path="/remarks"/>
    public GaussianProcess GaussianProcess(string name, ReadOnlySpan<double> inputs, Expr lengthScale, Expr variance,
        GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential, double jitter = 0) =>
        _model.GaussianProcess(Qualify(name), inputs, lengthScale, variance, kernel, jitter);

    /// <summary>Integrates out a Gaussian process in this scope and adds one joint Gaussian log likelihood.</summary>
    /// <remarks>
    /// To predict at other inputs, pass the qualified name to
    /// <see cref="Model.PredictGaussianProcess(string, ParameterDraws, ReadOnlySpan{double}, Expr?, ulong?, CancellationToken)"/>.
    /// </remarks>
    public void ObserveGaussianProcess(string name, ReadOnlySpan<double> inputs, ReadOnlySpan<double> observed,
        Expr lengthScale, Expr variance, Expr noiseVariance, Expr? mean = null,
        GaussianProcessKernel kernel = GaussianProcessKernel.SquaredExponential, double jitter = 0) =>
        _model.ObserveGaussianProcess(Qualify(name), inputs, observed, lengthScale, variance, noiseVariance, mean, kernel, jitter);
}
