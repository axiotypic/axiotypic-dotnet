// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.GaussianProcesses;

namespace Axiotypic.MachineLearning.GaussianProcesses;

/// <summary>Chooses the length scale of a kernel from the training data, then fits a Gaussian process with it.</summary>
/// <remarks>
/// <para>
/// Create a regressor with <see cref="GaussianProcessRegressors.EstimatedLengthScale"/>. The fit looks for the length
/// scale with the highest log marginal likelihood, which is the log density of the training responses under the
/// model. The variance of the kernel, the noise variance and the trend stay as you set them.
/// <see cref="ExactGaussianProcessModel.LengthScaleEstimate"/> on the fitted model says how the search went.
/// </para>
/// <para>
/// The search uses <see cref="Lbfgs"/> on the logarithm of the length scale, so every length that it tries is positive.
/// Each trial is the fit that <see cref="ExactGaussianProcessRegressor"/> would do at that length scale. The derivative
/// comes from the Cholesky factorization that gives the likelihood of that fit. See section 5.4 of
/// <see href="https://gaussianprocess.org/gpml/chapters/RW5.pdf">chapter 5 of Gaussian Processes for Machine
/// Learning</see> by Rasmussen and Williams.
/// </para>
/// <para>
/// A search that meets a limit or cannot improve does not throw. It returns the model for the last length scale that it
/// accepted. If the starting length scale fails the checks of <see cref="ExactGaussianProcessRegressor"/>, the fit
/// throws the same exception as that regressor. The fit adds no extra noise (jitter) to make a trial succeed.
/// </para>
/// <para>
/// Two kinds of trial make the search try a shorter step. One is a length scale whose covariance matrix fails the
/// checks. The other has a slope within the tolerance, but no earlier trial within about 10% of its length scale. A long
/// step can pass a peak and land where the likelihood is flat, and the slope alone cannot tell the two apart.
/// </para>
/// <para>
/// With little or no noise, long length scales make the covariance matrix close to singular. A trial can then need a
/// second factorization at higher precision, which takes much longer. Rounding in the likelihood can also hide the last
/// small steps to the peak. The search then tries many short steps and reports
/// <see cref="SolverStatus.LineSearchFailed"/> or <see cref="SolverStatus.Stagnation"/>, even if it is next to the peak.
/// Rounding differs between processors, so the same data can converge on one and not on another. A larger
/// <see cref="LbfgsOptions.GradientTolerance"/> avoids this and ends the search sooner.
/// </para>
/// <para>
/// For n rows, each trial takes time proportional to n³, about three times as long as a fit with a fixed kernel. The
/// search needs room for one n × n matrix more than <see cref="GaussianProcessRegressors.EstimateExactFitBytes"/>
/// reports, and for a second copy of the features and responses. The matrices of earlier trials can add to the peak until
/// the garbage collector runs. The fitted model is no larger than one with a fixed kernel.
/// </para>
/// <para>
/// Pass <c>Fit</c> one finite response per row of a nonempty feature matrix. The fitting methods that take observation
/// weights throw <see cref="NotSupportedException"/>.
/// </para>
/// </remarks>
public sealed class EstimatedLengthScaleGaussianProcessRegressor : Regressor<ExactGaussianProcessModel>
{
    private readonly DistanceKernel _initial;

    internal EstimatedLengthScaleGaussianProcessRegressor(DistanceKernel initialKernel, double noiseVariance,
        LinearTrend? trend, LbfgsOptions options)
    {
        _initial = initialKernel;
        NoiseVariance = noiseVariance;
        Trend = trend;
        Options = options;
    }

    /// <summary>The kernel at the length scale where the search starts. The fitted kernel has the same shape and
    /// variance.</summary>
    public Kernel InitialKernel => _initial;

    /// <summary>The fixed variance of the independent measurement error in each response, in squared response
    /// units.</summary>
    public double NoiseVariance { get; }

    /// <summary>The fixed prior for a linear trend, or null for a prior mean of zero.</summary>
    public LinearTrend? Trend { get; }

    /// <summary>The limits and the tolerance of the search.</summary>
    public LbfgsOptions Options { get; }

    /// <inheritdoc/>
    protected override ExactGaussianProcessModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken) =>
        Fit(features, targets, starting: null, cancellationToken);

    // Tests use the callback, which takes the number of the factorization that is about to start.
    internal ExactGaussianProcessModel Fit(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        Action<int>? starting, CancellationToken cancellationToken)
    {
        var responses = Fixed(_initial).PrepareResponses(features, targets).ToArray();
        var rows = new double[checked((int)features.FlattenedLength)];
        features.FlattenTo(rows);
        var search = new Search(this, rows, responses, starting, cancellationToken);
        var result = Lbfgs.Minimize(search.Evaluate, [0.0], Options);
        return search.Finish(result);
    }

    private ExactGaussianProcessRegressor Fixed(DistanceKernel kernel) => new(kernel, NoiseVariance, Trend);

    // The coordinate is u = log(ℓ/ℓ₀) for a start at ℓ₀. The first step of L-BFGS depends on the size of the starting
    // point, so log(ℓ) alone would make the search depend on the units of the features.
    private sealed class Search(EstimatedLengthScaleGaussianProcessRegressor plan, double[] rows, double[] responses,
        Action<int>? starting, CancellationToken cancellationToken)
    {
        // The largest difference in u, about 10% in ℓ, between a trial that may end the search and one before it.
        private const double Confirmation = 0.1;

        private readonly double[] _matrix = new double[checked(responses.Length * responses.Length)];
        private readonly List<double> _tried = [];
        private ExactGaussianProcessModel? _model;
        private double _modelCoordinate;
        private double _initialLogLikelihood;
        private int _factorizations;
        // Whether the search has rejected a trial for its small slope since the last one that it could use.
        private bool _rejected;

        // Returns the negative log marginal likelihood, because L-BFGS minimizes.
        public double Evaluate(ReadOnlySpan<double> point, Span<double> gradient)
        {
            var first = _factorizations == 0;
            // Let the collector reclaim the factor of the last trial before this one needs the space.
            _model = null;
            var coordinate = point[0];
            var kernel = KernelAt(coordinate);
            if (!(kernel.LengthScale > 0 && double.IsFinite(kernel.LengthScale)))
            {
                return double.NaN;
            }

            ExactGaussianProcessModel model;
            try
            {
                model = Fit(kernel, out var refined);
                gradient[0] = -model.LogLengthScaleDerivative(kernel, refined, _matrix, cancellationToken);
            }
            catch (Exception error) when (!first && error is InvalidOperationException or OverflowException)
            {
                // L-BFGS answers a value that is not a number with a shorter step.
                return double.NaN;
            }

            // The likelihood levels off where ℓ is far shorter or longer than every distance. A long step can pass the
            // peak and land there, and L-BFGS would accept the small slope. The steps before a peak are short, so ask for
            // a shorter one unless an earlier trial was close.
            if (!first && Math.Abs(gradient[0]) <= plan.Options.GradientTolerance
                && !_tried.Exists(other => Math.Abs(other - coordinate) <= Confirmation))
            {
                _rejected = true;
                return double.NaN;
            }

            _rejected = false;
            _tried.Add(coordinate);
            (_model, _modelCoordinate) = (model, coordinate);
            if (first)
            {
                _initialLogLikelihood = _model.LogMarginalLikelihood;
            }

            return -_model.LogMarginalLikelihood;
        }

        public ExactGaussianProcessModel Finish(LbfgsResult result)
        {
            var point = result.Point.Span[0];
            var kernel = KernelAt(point);

            // An accepted step ends with the trial that it accepts. A line search that fails ends somewhere else.
            var model = _model is not null && _modelCoordinate == point ? _model : Fit(kernel, out _);

            // L-BFGS cannot tell a rejected trial from one without a finite value.
            var status = result.Status == SolverStatus.NonFiniteValue && _rejected
                ? SolverStatus.LineSearchFailed : result.Status;
            model.LengthScaleEstimate = new LengthScaleEstimate(plan._initial.LengthScale, kernel.LengthScale,
                _initialLogLikelihood, model.LogMarginalLikelihood, result, status, _factorizations);
            return model;
        }

        private DistanceKernel KernelAt(double coordinate) =>
            plan._initial.WithLengthScale(plan._initial.LengthScale * Math.Exp(coordinate));

        private ExactGaussianProcessModel Fit(DistanceKernel kernel, out RefinedSystem? refined)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _factorizations++;
            starting?.Invoke(_factorizations);
            ReadOnlyTensorSpan<double> features = new(rows, [responses.Length, rows.Length / responses.Length]);
            return plan.Fixed(kernel).Condition(features, responses, _matrix, out refined, cancellationToken);
        }
    }
}
