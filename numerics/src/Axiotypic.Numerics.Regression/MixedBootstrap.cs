// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

public sealed partial class ParametricBootstrapTest
{
    /// <summary>Tests nested population terms by a parametric bootstrap of the mixed-model likelihood ratio.</summary>
    /// <remarks>
    /// Use ML for Gaussian fits or Laplace for counts. Construct the reduced specification with Without.
    /// Each replicate generates fresh random effects from the reduced covariance, then one shared
    /// response for the two refits. If the Gaussian population means or the offsets are so large that rounding could change the
    /// test, it first subtracts both from the observed response and fits the two models again. That does not change the ratio.
    /// See Davison and Hinkley (1997), chapter 4.
    /// </remarks>
    // The other overload compares fixed-effect fits. No fit is of both types, so a call can match only one of them.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters
    public static ParametricBootstrapTest Compare(MixedModelFit reduced, MixedModelFit full, int replicates,
        ulong seed, int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(full);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(replicates);
        var options = new ParallelOptions
        {
            CancellationToken = cancellationToken,
            MaxDegreeOfParallelism = maxDegreeOfParallelism,
        };
        cancellationToken.ThrowIfCancellationRequested();
        // Without the rows no comparison is possible, whatever the methods are.
        var small = reduced.Specification;
        var large = full.Specification;
        if (reduced.Method != full.Method || reduced.Method == MixedModelMethod.RestrictedMaximumLikelihood)
        {
            throw new ArgumentException("Supply Gaussian ML fits or Laplace fits for both models.");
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
            var residuals = GetPopulationResiduals(reduced);
            if (Refit(reduced, residuals, offset: null).Value is not MixedModelFit first ||
                Refit(full, residuals, offset: null).Value is not MixedModelFit second)
            {
                throw new InvalidOperationException("The models could not be fitted to the residuals of the reduced means.");
            }

            (reduced, full) = (first, second);
        }

        var observed = MixedStatistic(reduced, full);
        if (!double.IsFinite(observed))
        {
            throw new InvalidOperationException("The nested fits did not yield a valid likelihood ratio.");
        }

        var design = new MixedDesign(small);
        design.Update(reduced.Factors);
        var results = new ParametricBootstrapReplicate[replicates];
        Parallel.For(0, replicates, options, i =>
        {
            var rng = new Philox(((UInt128)0x4D495842 << 96) | seed, (uint)i);
            results[i] = RefitMixed(reduced, full, design, rng);
        });
        return new(observed, seed, results);
    }

    // Subtracts X b and the offsets from the response, for the population coefficients b. Both models contain X, so any b gives
    // the same likelihood ratio, and its own rounding does not matter. The compensated difference rounds only the small result.
    private static GaussianResponse GetPopulationResiduals(MixedModelFit fit)
    {
        var spec = fit.Specification;
        var values = ((GaussianResponse)spec.Response).Values;
        var residuals = new double[values.Length];
        for (var i = 0; i < residuals.Length; i++)
        {
            residuals[i] = LeastSquares.Difference(values[i], spec.Design.RowSpan(i), fit.Coefficients.AsReadOnlySpan(),
                -spec.OffsetAt(i));
        }

        return Response.Gaussian(Series.Create(residuals, name: spec.Response.Name));
    }

    private static FitResult<MixedModelFit> Refit(MixedModelFit fit, Response response, Offset? offset) =>
        GeneralizedLinearMixedModel.Fit(fit.Specification.WithResponse(response, offset), fit.Method, factorization: fit.Factorization);

    private static double MixedStatistic(MixedModelFit reduced, MixedModelFit full)
    {
        var statistic = 2 * (full.LogLikelihood - reduced.LogLikelihood);
        // Independently optimized nested fits can differ in either direction at a tie.
        // Count models have an inner mode solve as well as the outer optimization.
        var tolerance = 1e-12 * (1 + Math.Abs(reduced.LogLikelihood));
        if (reduced.Method == MixedModelMethod.Laplace)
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
        MixedDesign design, IRandomSource rng)
    {
        FitStatus? small = null;
        FitStatus? large = null;
        try
        {
            var spec = reduced.Specification;
            var scale = Math.Sqrt(reduced.Dispersion);
            var modes = new double[design.Dimension];
            for (var i = 0; i < modes.Length; i++)
            {
                modes[i] = scale * NormalDistribution.Standard.Sample(rng);
            }

            var means = new double[reduced.ObservationCount];
            for (var i = 0; i < means.Length; i++)
            {
                var eta = design.Multiply(i, modes)
                    + TensorPrimitives.Dot(spec.Design.RowSpan(i), reduced.Coefficients.AsReadOnlySpan())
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

            var response = Simulate(spec.Response, means, scale, rng);
            var a = Refit(reduced, response, spec.Offset);
            small = a.Status;
            var b = Refit(full, response, spec.Offset);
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
