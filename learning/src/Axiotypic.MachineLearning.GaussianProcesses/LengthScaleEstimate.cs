// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Optimization;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>Reports how a fit from <see cref="GaussianProcessRegressors.EstimatedLengthScale"/> chose its length
/// scale.</summary>
/// <remarks>
/// <para>
/// Read <see cref="Converged"/> before you use the model. A search that stops early still gives a model, fitted at the
/// last length scale that it accepted.
/// </para>
/// <para>
/// A length scale is a distance between rows of features, so it has the units of the features. In a pipeline
/// these are the units after the earlier steps. The search works with the natural logarithm of the length scale, and a
/// derivative is the change in the log marginal likelihood per unit of that logarithm. One unit multiplies the length
/// scale by e, about 2.718.
/// </para>
/// </remarks>
public sealed class LengthScaleEstimate
{
    internal LengthScaleEstimate(double initialLengthScale, double lengthScale, double initialLogMarginalLikelihood,
        double logMarginalLikelihood, LbfgsResult search, SolverStatus status, int factorizations)
    {
        InitialLengthScale = initialLengthScale;
        LengthScale = lengthScale;
        InitialLogMarginalLikelihood = initialLogMarginalLikelihood;
        LogMarginalLikelihood = logMarginalLikelihood;
        GradientNorm = search.GradientNorm;
        Iterations = search.Iterations;
        Status = status;
        Factorizations = factorizations;
    }

    /// <summary>The length scale where the search started, in feature units.</summary>
    public double InitialLengthScale { get; }

    /// <summary>The length scale of the fitted model, in feature units.</summary>
    public double LengthScale { get; }

    /// <summary>The log marginal likelihood at <see cref="InitialLengthScale"/>.</summary>
    public double InitialLogMarginalLikelihood { get; }

    /// <summary>The log marginal likelihood at <see cref="LengthScale"/>. It is the same number as
    /// <see cref="ExactGaussianProcessModel.LogMarginalLikelihood"/>.</summary>
    public double LogMarginalLikelihood { get; }

    /// <summary>The absolute derivative of the log marginal likelihood with respect to the natural logarithm of the
    /// length scale, at <see cref="LengthScale"/>.</summary>
    /// <remarks>For example, at 0.01 a length scale 1% longer or shorter changes the log marginal likelihood by about
    /// 0.0001. The search converges when this is at most <see cref="LbfgsOptions.GradientTolerance"/>. It is infinite if
    /// the derivative at the start exceeds the range of double precision.</remarks>
    public double GradientNorm { get; }

    /// <summary>The number of steps that the search accepted. Zero means that it stayed at the start.</summary>
    public int Iterations { get; }

    /// <summary>The number of training covariance matrices that the fit factorized, or tried to.</summary>
    /// <remarks>Each length scale that the search tries needs one, including those that it rejects. A search that stops
    /// part way through a step needs one more, to return to the last length scale that it accepted. This counts matrices.
    /// If a matrix is close to singular, the fit factorizes it a second time at higher precision, which takes much longer
    /// and does not add to the count.</remarks>
    public int Factorizations { get; }

    /// <summary>The reason that the search stopped.</summary>
    /// <remarks><see cref="SolverStatus.LineSearchFailed"/> means that no trial of the last step was good enough. The
    /// search may have rejected them all because the likelihood was flat there. <see cref="SolverStatus.NonFiniteValue"/>
    /// means that the last step had no trial with a finite likelihood and slope, or that the slope at the start is not
    /// finite.</remarks>
    public SolverStatus Status { get; }

    /// <summary>Whether <see cref="GradientNorm"/> met the tolerance.</summary>
    /// <remarks>A small slope does not prove that this is the best length scale. The slope is also close to zero where the
    /// likelihood is flat. For example, a start far shorter than every distance between rows converges at once, with zero
    /// <see cref="Iterations"/>. The likelihood can also have several peaks, and the search stops at one of them. Compare
    /// <see cref="LengthScale"/> with the distances in your data, and try more than one start.</remarks>
    public bool Converged => Status == SolverStatus.Converged;
}
