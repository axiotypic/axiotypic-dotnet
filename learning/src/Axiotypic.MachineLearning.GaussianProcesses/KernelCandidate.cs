// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>One kernel in a discrete prior, and what the training data say about it.</summary>
/// <remarks>Suppose two kernels start with equal prior mass. If the first gives the training
/// responses twice the density of the second, the posterior probabilities are 2/3 and 1/3.
/// These probabilities compare only the candidates in this fit.</remarks>
public sealed class KernelCandidate
{
    internal KernelCandidate(Kernel kernel, double priorMass, double posteriorMass, double logMarginalLikelihood,
        double varianceScale)
    {
        Kernel = kernel;
        PriorMass = priorMass;
        PosteriorMass = posteriorMass;
        LogMarginalLikelihood = logMarginalLikelihood;
        VarianceScale = varianceScale;
    }

    /// <summary>Covariance function in units of the common variance scale.</summary>
    public Kernel Kernel { get; }

    /// <summary>Probability of this kernel before the data, after dividing by the sum of the masses supplied.</summary>
    public double PriorMass { get; }

    /// <summary>Probability of this kernel given the training data. Predictions weight it by this.</summary>
    public double PosteriorMass { get; }

    /// <summary>Natural log density of the training responses under this kernel, with the variance scale integrated
    /// out.</summary>
    /// <remarks>The posterior mass is proportional to the prior mass times this density. A log
    /// density difference of <c>ln(2)</c> corresponds to a density ratio of two.</remarks>
    public double LogMarginalLikelihood { get; }

    /// <summary>Scale of the scaled inverse chi-squared distribution of the common variance, given the training data and
    /// this kernel.</summary>
    /// <remarks>
    /// Let Q be the sum of squared residuals after accounting for the training covariance at
    /// unit scale. For prior degrees of freedom ν₀, prior scale s₀² and n responses, the updated
    /// scale is <c>(ν₀ s₀² + Q) / (ν₀ + n)</c>. For example, a single response of 2 with prior mean
    /// zero and unit-scale response variance 2 gives Q = 2² / 2 = 2. With ν₀ = 4 and s₀² = 1,
    /// the updated scale is 6/5. To get the mean variance when ν = ν₀ + n exceeds 2, multiply
    /// the updated scale by ν / (ν − 2).
    /// </remarks>
    public double VarianceScale { get; }
}
