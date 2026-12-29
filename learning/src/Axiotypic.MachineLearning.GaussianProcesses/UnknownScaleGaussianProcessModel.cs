// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>
/// Predicts with an unknown overall variance and one or more possible kernels. Each kernel gives
/// a Student t distribution weighted by its probability given the training data.
/// </summary>
/// <remarks>
/// <para>
/// Use <see cref="RegressionModel.Predict"/> for means alone. For intervals at individual query
/// rows use <see cref="PredictLatent"/> for the underlying function or <see cref="PredictObservations"/>
/// for new readings. For a difference, sum or maximum across rows, use a joint prediction to
/// preserve the dependence between them.
/// </para>
/// <para>
/// All queries need the training columns in the same order and units. The model keeps one
/// exact fit per kernel, including training data. It cannot be saved yet. Several threads can
/// predict at once. Only the four distribution methods on this class accept a cancellation token.
/// </para>
/// </remarks>
public sealed class UnknownScaleGaussianProcessModel : RegressionModel
{
    internal const int CancellationInterval = 64;

    // Each model describes the process at a common variance of one.
    private readonly ExactGaussianProcessModel[] _models;
    private readonly KernelCandidate[] _candidates;

    internal UnknownScaleGaussianProcessModel(ExactGaussianProcessModel[] models, KernelCandidate[] candidates,
        UnknownScaleGaussianProcessRegressor estimator, int observationCount, double logMarginalLikelihood)
        : base(models[0].FeatureCount)
    {
        _models = models;
        _candidates = candidates;
        ScalePrior = estimator.Scale;
        RelativeNoiseVariance = estimator.RelativeNoiseVariance;
        Trend = estimator.Trend;
        DegreesOfFreedom = estimator.Scale.DegreesOfFreedom + observationCount;
        LogMarginalLikelihood = logMarginalLikelihood;
    }

    /// <summary>Each kernel with its probability before and after the training data, in the order supplied.</summary>
    public IReadOnlyList<KernelCandidate> Candidates => _candidates.AsReadOnly();

    /// <summary>Degrees of freedom shared by the Student t components, equal to the prior degrees
    /// of freedom plus the number of training rows.</summary>
    public double DegreesOfFreedom { get; }

    /// <summary>Prior for the common variance scale.</summary>
    public VarianceScalePrior ScalePrior { get; }

    /// <summary>Noise variance in each observation when the common variance is one.</summary>
    /// <remarks>Given a common variance v, the noise variance is v times this value. For an
    /// observation prediction, the model averages over v as well as over the kernels.</remarks>
    public double RelativeNoiseVariance { get; }

    /// <summary>Prior for a linear trend, or null for a prior mean of zero.</summary>
    public LinearTrend? Trend { get; }

    /// <summary>Natural logarithm of the training response density after averaging over the common
    /// variance and the candidate kernels.</summary>
    /// <remarks>First average the densities using the prior kernel probabilities, then take the
    /// logarithm. Compare fits on the same training data in the same units.</remarks>
    public double LogMarginalLikelihood { get; }

    /// <summary>Returns the distribution of the latent function at each query row.</summary>
    /// <param name="features">A finite matrix with one row per query and one column per training feature.</param>
    /// <param name="cancellationToken">Requests cancellation during the calculation.</param>
    /// <returns>One distribution per query in row order, excluding fresh measurement noise.
    /// Use <see cref="StudentTMarginals.GetInterval"/> for a predictive interval.</returns>
    /// <exception cref="ArgumentNullException">The feature matrix is null.</exception>
    /// <exception cref="ArgumentException">The matrix has the wrong shape or a feature is nonfinite.</exception>
    /// <exception cref="OverflowException">A required covariance or result exceeds the range of a double.</exception>
    /// <exception cref="InvalidOperationException">A result cannot be calculated to working precision.</exception>
    /// <exception cref="OperationCanceledException">The caller requested cancellation.</exception>
    public StudentTMarginals PredictLatent(Tensor<double> features, CancellationToken cancellationToken = default) =>
        PredictMarginals(features, noisy: false, cancellationToken);

    /// <summary>Returns the distribution of a new noisy observation at each query row.</summary>
    /// <returns>One distribution per query in row order. Its mean matches the latent mean.
    /// Even at a training input, a new reading includes a fresh measurement error.</returns>
    /// <inheritdoc cref="PredictLatent"/>
    public StudentTMarginals PredictObservations(Tensor<double> features, CancellationToken cancellationToken = default) =>
        PredictMarginals(features, noisy: true, cancellationToken);

    /// <summary>Returns the joint distribution of the latent function at all query rows.</summary>
    /// <returns>A distribution for the entire vector of function values. Repeating the same
    /// input refers to the same function value in each draw, up to rounding.</returns>
    /// <remarks>For q queries, each kernel needs a q × q covariance matrix. Use
    /// <see cref="PredictLatent"/> if you need only separate intervals.</remarks>
    /// <exception cref="OverflowException">A prediction matrix is too large for one array or a
    /// required covariance or result exceeds the range of a double.</exception>
    /// <inheritdoc cref="PredictLatent"/>
    public JointStudentTPrediction PredictJointLatent(Tensor<double> features,
        CancellationToken cancellationToken = default) => PredictJoint(features, noisy: false, null, cancellationToken);

    /// <summary>Returns the joint distribution of one new noisy observation at every query row.</summary>
    /// <returns>A joint distribution in query order. Two rows with identical inputs represent
    /// two separate measurements.</returns>
    /// <remarks>Given the common variance, the new measurement errors are independent, even at
    /// equal inputs. Each draw shares that variance across rows and with the function. Adding
    /// noise of a fixed variance to latent draws would lose this dependence.</remarks>
    /// <exception cref="OverflowException">A prediction matrix is too large for one array or a
    /// required covariance or result exceeds the range of a double.</exception>
    /// <inheritdoc cref="PredictLatent"/>
    public JointStudentTPrediction PredictJointObservations(Tensor<double> features,
        CancellationToken cancellationToken = default) => PredictJoint(features, noisy: true, null, cancellationToken);

    /// <inheritdoc/>
    protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        if (_models.Length == 1)
        {
            _models[0].PredictInto(features, destination);
            return;
        }

        var means = new double[_models.Length][];
        for (var i = 0; i < means.Length; i++)
        {
            means[i] = new double[destination.Length];
            _models[i].PredictInto(features, means[i]);
        }

        for (var q = 0; q < destination.Length; q++)
        {
            destination[q] = Average(_candidates, means, q);
        }
    }

    private StudentTMarginals PredictMarginals(Tensor<double> features, bool noisy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(features);
        var means = new double[_models.Length][];
        var variances = new double[_models.Length][];
        var clamped = 0;
        for (var i = 0; i < _models.Length; i++)
        {
            var result = noisy ? _models[i].PredictObservations(features, cancellationToken)
                : _models[i].PredictLatent(features, cancellationToken);
            means[i] = result.Mean.ToArray();
            variances[i] = result.Variance.ToArray();
            clamped += result.ClampedVarianceCount;
        }

        return new StudentTMarginals(DegreesOfFreedom, _candidates, means, variances, clamped);
    }

    // Tests can request cancellation after a known amount of work without racing the prediction thread.
    internal JointStudentTPrediction PredictJoint(Tensor<double> features, bool noisy,
        Action<JointPredictionStep, int>? completed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        var means = new double[_models.Length][];
        var covariances = new double[_models.Length][];
        var clamped = 0;
        for (var i = 0; i < _models.Length; i++)
        {
            var result = _models[i].PredictJointLatent(features, cancellationToken);
            completed?.Invoke(JointPredictionStep.Kernel, i + 1);
            cancellationToken.ThrowIfCancellationRequested();
            means[i] = result.Mean.ToArray();
            cancellationToken.ThrowIfCancellationRequested();
            var covariance = new double[checked(means[i].Length * means[i].Length)];
            cancellationToken.ThrowIfCancellationRequested();
            result.Covariance.FlattenTo(covariance);
            if (noisy)
            {
                for (var q = 0; q < means[i].Length; q++)
                {
                    if (q % CancellationInterval == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    covariance[q * (means[i].Length + 1)] += RelativeNoiseVariance;
                    completed?.Invoke(JointPredictionStep.Noise, q + 1);
                }
            }

            covariances[i] = covariance;
            clamped += result.ClampedVarianceCount;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new JointStudentTPrediction(DegreesOfFreedom, _candidates, means, covariances, clamped, completed,
            cancellationToken);
    }

    // The mean over the kernels, rounded once. It does not depend on the order of the kernels.
    internal static double Average(KernelCandidate[] candidates, double[][] values, int index)
    {
        if (candidates.Length == 1)
        {
            return values[0][index];
        }

        var sum = new ExactProductSum();
        for (var i = 0; i < candidates.Length; i++)
        {
            sum.AddProduct(candidates[i].PosteriorMass, values[i][index]);
        }

        return sum.GetSum();
    }

    // The covariance of two queries over the kernels and the variance scale: the mean of the covariances given each
    // kernel, plus the covariance of its means. For ν degrees of freedom a unit covariance c becomes ν s² c / (ν - 2).
    internal static double Covariance(double degreesOfFreedom, KernelCandidate[] candidates, double[][] means,
        double[][] covariances, int entry, (int Index, double Mean) first, (int Index, double Mean) second)
    {
        var sum = new ExactProductSum();
        for (var i = 0; i < candidates.Length; i++)
        {
            if (candidates[i].PosteriorMass == 0)
            {
                continue;
            }

            var within = new ExactProductSum();
            if (degreesOfFreedom > 2)
            {
                within.AddProduct(candidates[i].VarianceScale, covariances[i][entry]);
                within.Multiply(degreesOfFreedom / (degreesOfFreedom - 2));
            }
            else if (covariances[i][entry] > 0)
            {
                // Only marginal variances are requested at these degrees of freedom. A point mass
                // contributes only to the variation between means, but any spread gives infinite variance.
                return double.PositiveInfinity;
            }

            var between = ExactProductSum.Difference(means[i][first.Index], first.Mean);
            between.Multiply(ExactProductSum.Difference(means[i][second.Index], second.Mean));
            within.Add(between);
            within.Multiply(candidates[i].PosteriorMass);
            sum.Add(within);
        }

        var result = sum.GetSum();
        return double.IsFinite(result) ? result
            : throw new OverflowException("A predictive covariance exceeded the range of double precision.");
    }
}

internal enum JointPredictionStep { Kernel, Noise, Mean, Pair }
