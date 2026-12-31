// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>Fits a Gaussian process whose overall variance is unknown and whose kernel is one of a short list.</summary>
/// <remarks>
/// One unknown variance multiplies the kernel, the covariance of the trend coefficients and
/// the noise variance. Integrating over this multiplier gives a Student t distribution for each
/// kernel. The fit weights these distributions by the posterior probabilities of the kernels.
/// The predictive mean is a weighted average of means. Predictive intervals come from the whole
/// mixture, so averaging interval endpoints generally gives the wrong answer.
/// <para>
/// The fit conditions on the training data once per kernel. It takes the time and memory of that many exact fits, and
/// rejects a training covariance for the same reasons as <see cref="ExactGaussianProcessRegressor"/>.
/// A failure for one kernel stops the fit, even if you gave that kernel very little prior weight.
/// </para>
/// <para>
/// Pass <c>Fit</c> one finite response per row of a nonempty feature matrix. A trend must have
/// one slope for each column. Kernel probabilities weight models. The fitting methods that take
/// observation weights throw <see cref="NotSupportedException"/>.
/// </para>
/// </remarks>
public sealed class UnknownScaleGaussianProcessRegressor : Regressor<UnknownScaleGaussianProcessModel>
{
    private readonly Kernel[] _kernels;
    private readonly double[] _priorMasses;

    internal UnknownScaleGaussianProcessRegressor(Kernel[] kernels, double[] priorMasses, double relativeNoiseVariance,
        VarianceScalePrior scale, LinearTrend? trend)
    {
        _kernels = kernels;
        Kernels = ImmutableCollectionsMarshal.AsImmutableArray(kernels);
        _priorMasses = priorMasses;
        RelativeNoiseVariance = relativeNoiseVariance;
        Scale = scale;
        Trend = trend;
    }

    /// <summary>Kernels in units of the common variance scale, in the order supplied.</summary>
    public IReadOnlyList<Kernel> Kernels { get; }

    /// <summary>Prior probabilities normalized to sum to one, in the order of <see cref="Kernels"/>.</summary>
    public ReadOnlySpan<double> PriorMasses => _priorMasses;

    /// <summary>Observation noise variance when the common variance is one.</summary>
    public double RelativeNoiseVariance { get; }

    /// <summary>Prior for the common variance scale.</summary>
    public VarianceScalePrior Scale { get; }

    /// <summary>Prior for a linear trend, or null for a prior mean of zero. Its covariance is in units of the common
    /// variance scale. The prior mean of the trend at each input is in response units.</summary>
    public LinearTrend? Trend { get; }

    /// <inheritdoc/>
    protected override UnknownScaleGaussianProcessModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
    {
        var models = new ExactGaussianProcessModel[_kernels.Length];
        var evidence = new double[models.Length];
        var scales = new double[models.Length];
        var largest = double.NegativeInfinity;
        for (var i = 0; i < models.Length; i++)
        {
            var estimator = new ExactGaussianProcessRegressor(_kernels[i], RelativeNoiseVariance, Trend);
            try
            {
                models[i] = estimator.FitSpan(features, targets, options, cancellationToken);
            }
            catch (InvalidOperationException error) when (models.Length > 1)
            {
                throw new InvalidOperationException($"Kernel {i} cannot be fitted. {error.Message}", error);
            }

            (evidence[i], scales[i]) = IntegrateScale(models[i].Likelihood, targets.Length);
            if (!double.IsFinite(evidence[i]) || !(scales[i] > 0 && double.IsFinite(scales[i])))
            {
                throw new OverflowException(
                    "The common variance or its log marginal likelihood exceeded the range of double precision.");
            }

            largest = Math.Max(largest, Math.Log(_priorMasses[i]) + evidence[i]);
        }

        // Divide by the largest term first, so that at least one weight is 1 however small the likelihoods are. The
        // exact sum does not depend on the order of the kernels.
        var weights = new double[models.Length];
        var total = new ExactProductSum();
        for (var i = 0; i < weights.Length; i++)
        {
            weights[i] = Math.Exp(Math.Log(_priorMasses[i]) + evidence[i] - largest);
            total.AddProduct(weights[i], 1);
        }

        var sum = total.GetSum();
        var candidates = new KernelCandidate[models.Length];
        for (var i = 0; i < weights.Length; i++)
        {
            weights[i] /= sum;
            candidates[i] = new KernelCandidate(_kernels[i], _priorMasses[i], weights[i], evidence[i], scales[i]);
        }

        return new UnknownScaleGaussianProcessModel(models, candidates, this, targets.Length,
            largest + Math.Log(sum));
    }

    // Integrates the common variance v over its prior, given the density of the responses at v = 1. For n responses and
    // the quadratic form Q the result is proportional to (1 + Q / (ν₀ s₀²))^(-(ν₀ + n) / 2). Returns its logarithm and
    // the scale of the distribution of v that remains. The terms are arranged so that a large ν₀ gives the density for
    // the fixed variance s₀², with no large terms left to cancel.
    private (double LogDensity, double Scale) IntegrateScale(in LikelihoodTerms unit, int n)
    {
        var (prior, scale) = (Scale.DegreesOfFreedom, Scale.Scale);
        var total = prior + n;
        var half = 0.5 * n;
        var growth = GammaFunctions.LogOnePlus(n / prior);

        // log Γ(total / 2) - log Γ(prior / 2), and the powers of prior × scale / 2.
        var normalization = 0.5 * prior * growth - half
            + GammaFunctions.LogGammaRemainder(0.5 * total) - GammaFunctions.LogGammaRemainder(0.5 * prior)
            + half * (growth - Math.Log(scale));

        // Q / (ν₀ s₀²). If the first division loses range, divide by the scale first. The prior degrees
        // are bounded, so this recovers a representable ratio even for extreme response units.
        var perDegree = unit.HalfQuadratic / (0.5 * prior);
        var ratio = double.IsNormal(perDegree) ? perDegree / scale : unit.HalfQuadratic / scale / (0.5 * prior);
        var quadratic = double.IsFinite(ratio) ? GammaFunctions.LogOnePlus(ratio)
            : Math.Log(unit.HalfQuadratic) - Math.Log(0.5 * prior) - Math.Log(scale);
        return (normalization + unit.LogNormalization - 0.5 * total * quadratic,
            scale * (prior / total) + unit.HalfQuadratic * (2 / total));
    }
}
