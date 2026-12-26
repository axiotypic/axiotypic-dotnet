// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Bayesian;

public sealed partial class ModelScope
{
    /// <summary>Declares prediction rows in this scope with any continuous distribution, without adding evidence.</summary>
    /// <inheritdoc cref="Model.Outcome(string, RealDistribution, int)"/>
    public void Outcome(string name, RealDistribution distribution, int count) =>
        _model.Outcome(Qualify(name), distribution, count);

    /// <summary>Declares prediction rows of successes in known trials in this scope, without adding evidence.</summary>
    /// <inheritdoc cref="Model.Outcome(string, SuccessDistribution, ReadOnlySpan{int})"/>
    public void Outcome(string name, SuccessDistribution distribution, ReadOnlySpan<int> trials) =>
        _model.Outcome(Qualify(name), distribution, trials);

    /// <summary>Declares prediction rows of counts with no known upper limit in this scope, without adding evidence.</summary>
    /// <inheritdoc cref="Model.Outcome(string, CountDistribution, int)"/>
    public void Outcome(string name, CountDistribution distribution, int count) =>
        _model.Outcome(Qualify(name), distribution, count);

    /// <summary>Declares prediction rows in this scope from a training specification and new inputs.</summary>
    /// <inheritdoc cref="Model.Outcome(string, RegressionSpec, DesignMatrix, CoefficientExpr, Offset?, ReadOnlySpan{int}, Expr?, Expr?, IReadOnlyList{GroupEffect}?)"/>
    public void Outcome(string name, RegressionSpec spec, DesignMatrix rows, CoefficientExpr coefficients,
        Offset? offset = null, ReadOnlySpan<int> trials = default, Expr? standardDeviation = null,
        Expr? additionalPredictor = null, IReadOnlyList<GroupEffect>? varying = null) =>
        _model.Outcome(Qualify(name), spec, rows, coefficients, offset, trials, standardDeviation, additionalPredictor, varying);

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
