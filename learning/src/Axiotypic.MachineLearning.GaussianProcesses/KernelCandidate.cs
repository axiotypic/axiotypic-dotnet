// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>One kernel in a discrete prior, and what the training data say about it.</summary>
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
    public double LogMarginalLikelihood { get; }

    /// <summary>Scale of the scaled inverse chi-squared distribution of the common variance, given the training data and
    /// this kernel.</summary>
    /// <remarks>It is a weighted mean of the prior scale and the mean square of the standardized residuals.</remarks>
    public double VarianceScale { get; }
}
