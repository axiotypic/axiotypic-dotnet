// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed partial class ParametricBootstrapTest
{
    /// <summary>Tests nested population terms by a parametric bootstrap of the mixed-model likelihood ratio.</summary>
    /// <remarks>
    /// <para>
    /// Remove only population terms. Keep the grouping, varying coefficients and covariance structure fixed.
    /// For Gaussian fits, use maximum likelihood (ML). Restricted likelihoods depend on the population
    /// columns, so fits with different columns cannot be compared that way.
    /// </para>
    /// For counts, use Laplace for both fits or adaptive quadrature of the same order for both.
    /// Construct the reduced specification with <c>Without</c>.
    /// Each replicate generates fresh random effects from the reduced covariance, then one shared
    /// response for the two refits. If the Gaussian population means or the offsets are so large that rounding could change the
    /// test, it first fits each model again, to the observed response less both. That does not change the ratio.
    /// See section 5 of <see href="https://doi.org/10.18637/jss.v059.i09">Halekoh and Højsgaard (2014)</see>.
    /// </remarks>
    /// <exception cref="OperationCanceledException">
    /// The caller canceled the run. The method waits for active refits to stop before it throws.
    /// </exception>
    // The other overload compares fixed-effect fits. No fit is of both types, so a call can match only one of them.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters
    public static ParametricBootstrapTest Compare(MixedModelFit reduced, MixedModelFit full, int replicates,
        ulong seed, int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
        => CompareCore(reduced, full, replicates, seed, maxDegreeOfParallelism, null, null, cancellationToken);

    /// <summary>Runs the mixed bootstrap with separate controls and ordered records for the two models.</summary>
    /// <remarks>Supply both sets of replacement controls only for <see cref="RefitPolicy.Explicit"/>.</remarks>
    /// <exception cref="OperationCanceledException">The caller canceled the run. No partial records are returned.</exception>
    public static ParametricBootstrapTest CompareMixedRecorded(MixedModelFit reduced, MixedModelFit full, int replicates,
        ulong seed, RefitPolicy policy, MixedFitOptions? reducedOptions = null, MixedFitOptions? fullOptions = null,
        int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return CompareCore(reduced, full, replicates, seed, maxDegreeOfParallelism,
            BootstrapRefits.Resolve(reduced, policy, reducedOptions, replicates),
            BootstrapRefits.Resolve(full, policy, fullOptions, replicates), cancellationToken);
    }

    private static ParametricBootstrapTest CompareCore(MixedModelFit reduced, MixedModelFit full, int replicates,
        ulong seed, int maxDegreeOfParallelism, BootstrapRefits? reducedRefits, BootstrapRefits? fullRefits,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(full);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(replicates);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        cancellationToken.ThrowIfCancellationRequested();
        // Without the rows no comparison is possible, whatever the methods are.
        var small = reduced.Specification;
        var large = full.Specification;
        if (reduced.Method != full.Method || reduced.QuadratureOrder != full.QuadratureOrder
            || reduced.Method == MixedModelMethod.RestrictedMaximumLikelihood)
        {
            throw new ArgumentException("Supply two Gaussian ML fits, or two count fits with the same method and quadrature order.");
        }

        RegressionFit.CheckPopulationColumns(small, large, full.Rank);
        if (small.Varying.Count != large.Varying.Count)
        {
            throw new ArgumentException("Keep the same varying blocks in both fits.");
        }

        for (var i = 0; i < small.Varying.Count; i++)
        {
            var a = small.Varying[i];
            var b = large.Varying[i];
            if (a.Covariance != b.Covariance || a.Design != b.Design || a.Groups != b.Groups)
            {
                throw new ArgumentException("Use Without to preserve the group designs and membership.");
            }
        }

        if (reduced.Method == MixedModelMethod.MaximumLikelihood && (reduced.LosesMeans() || full.LosesMeans()))
        {
            // The likelihood of each model does not depend on its own means, so subtract those. If the tested terms are large, the
            // means of the other model would leave them in the response.
            reduced = WithoutMeans(reduced, reducedRefits, cancellationToken);
            full = WithoutMeans(full, fullRefits, cancellationToken);
        }

        var observed = MixedStatistic(reduced, full);
        if (!double.IsFinite(observed))
        {
            throw new InvalidOperationException("The nested fits did not yield a valid likelihood ratio.");
        }

        var design = new MixedDesign(small);
        design.Update(reduced.Factors);
        var results = new ParametricBootstrapReplicate[replicates];
        ReplicateLoop.Run(replicates, maxDegreeOfParallelism, () => results, (i, results) =>
        {
            var rng = PhiloxStreams.Create(seed, RandomStreamOperation.RegressionMixedBootstrap, job: i);
            results[i] = RefitMixed(reduced, full, design, rng, reducedRefits, fullRefits, i, cancellationToken);
        }, finish: null, progress: null, cancellationToken);
        return new(observed, seed, results)
        {
            Operation = RandomStreamOperation.RegressionMixedBootstrap,
            ReducedRefits = reducedRefits,
            FullRefits = fullRefits,
        };
    }

    private static MixedModelFit WithoutMeans(MixedModelFit fit, BootstrapRefits? capture, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var response = RegressionFit.SubtractMeans(fit.Specification, fit.Coefficients);
        return Refit(fit, response, null, capture, null, cancellationToken).Value as MixedModelFit
            ?? throw new InvalidOperationException("A model could not be fitted to the response less its population means.");
    }

    internal static FitResult<MixedModelFit> Refit(MixedModelFit fit, Response response, Offset? offset,
        BootstrapRefits? capture, int? index, CancellationToken cancellationToken)
    {
        var spec = fit.Specification.WithResponse(response, offset);
        if (capture is not null)
        {
            return capture.FitMixed(spec, index, cancellationToken);
        }

        // The bootstrap compares likelihoods, so leave out the second derivatives.
        var defaults = new MixedFitOptions();
        return GeneralizedLinearMixedModel.FitCore(spec, fit.Method, defaults.MaxIterations, defaults.Tolerance, fit.Factorization,
            Math.Max(1, fit.QuadratureOrder), record: null, new(cancellationToken), MixedCovarianceMethod.KnownVariances);
    }

    private static double MixedStatistic(MixedModelFit reduced, MixedModelFit full)
    {
        var statistic = 2 * (full.LogLikelihood - reduced.LogLikelihood);
        // Independently optimized nested fits can differ in either direction at a tie.
        // Count models have an inner mode solve as well as the outer optimization.
        var tolerance = 1e-12 * (1 + Math.Abs(reduced.LogLikelihood));
        if (reduced.QuadratureOrder > 0)
        {
            tolerance = Math.Max(tolerance, 1e-8);
        }

        if (Math.Abs(statistic) <= tolerance)
        {
            return 0;
        }

        return statistic > 0 ? statistic : double.NaN;
    }

    private static ParametricBootstrapReplicate RefitMixed(MixedModelFit reduced, MixedModelFit full,
        MixedDesign design, IRandomSource rng, BootstrapRefits? reducedRefits, BootstrapRefits? fullRefits, int index,
        CancellationToken cancellationToken)
    {
        FitStatus? small = null;
        FitStatus? large = null;
        try
        {
            var spec = reduced.Specification;
            var cancellation = new FitCancellation(cancellationToken);
            var scale = Math.Sqrt(reduced.Dispersion);
            var modes = new double[design.Dimension];
            for (var i = 0; i < modes.Length; i++)
            {
                cancellation.CheckRow(i);
                modes[i] = scale * NormalDistribution.Standard.Sample(rng);
            }

            var means = new double[reduced.ObservationCount];
            for (var i = 0; i < means.Length; i++)
            {
                cancellation.CheckRow(i);
                var eta = design.Multiply(i, modes)
                    + PinnedPrimitives.Dot(spec.Design.RowSpan(i), reduced.Coefficients.AsReadOnlySpan())
                    + spec.OffsetAt(i);
                if (!double.IsFinite(eta))
                {
                    return new(null, null, double.NaN);
                }

                means[i] = RegressionSpec.Mean(spec.Link, eta);
                if (spec.Link == Link.Log && means[i] > int.MaxValue)
                {
                    return new(null, null, double.NaN);
                }
            }

            var response = Simulate(spec.Response, means, scale, rng, cancellation);
            var a = Refit(reduced, response, spec.Offset, reducedRefits, index, cancellationToken);
            small = a.Status;
            cancellation.Check();
            var b = Refit(full, response, spec.Offset, fullRefits, index, cancellationToken);
            large = b.Status;
            if (a.Value is MixedModelFit first && b.Value is MixedModelFit second)
            {
                return new(small, large, MixedStatistic(first, second));
            }
        }
        catch (ArithmeticException)
        {
            // Preserve the failed replicate and its position in the Monte Carlo bounds.
        }

        return new(small, large, double.NaN);
    }
}
