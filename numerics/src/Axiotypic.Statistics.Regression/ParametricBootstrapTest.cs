// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Upper-tail parametric bootstrap of a nested F or likelihood-ratio statistic for fixed or mixed models.</summary>
/// <remarks>
/// The smaller model represents the null hypothesis that the extra terms are unnecessary. Simulate new
/// responses under that model and fit both models to each simulated data set. The fraction of simulated
/// improvements as large as the observed one estimates how surprising that improvement is under the null.
/// Check <see cref="Failed"/> before interpreting <see cref="PValue"/>.
/// </remarks>
public sealed partial class ParametricBootstrapTest : IContentSource
{
    /// <summary>Shows the test statistic, repeat counts and p-value or its bounds if any repeat failed.</summary>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return ResamplingContent.Describe(this, options);
    }

    /// <summary>Writes the results in the invariant culture with the default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    private ParametricBootstrapTest(double statistic, ulong seed, ParametricBootstrapReplicate[] replicates)
    {
        Statistic = statistic;
        Seed = seed;
        Replicates = ImmutableCollectionsMarshal.AsImmutableArray(replicates);
        var cutoff = StatisticTies.GetCutoff(statistic, StatisticTies.BootstrapTolerance);
        foreach (var replicate in replicates)
        {
            if (!replicate.Succeeded)
            {
                Failed++;
            }
            else if (replicate.Statistic >= cutoff)
            {
                Extreme++;
            }
        }
    }

    /// <summary>Gets the observed fixed Gaussian F statistic or the count or mixed-model likelihood ratio.</summary>
    public double Statistic { get; }
    /// <summary>Gets the seed for replaying the experiment.</summary>
    public ulong Seed { get; }
    /// <summary>Gets the restricted model's refits if capture was requested.</summary>
    public BootstrapRefits? ReducedRefits { get; private init; }
    /// <summary>Gets the full model's refits if capture was requested.</summary>
    public BootstrapRefits? FullRefits { get; private init; }
    /// <summary>Whether a fixed-effects Gaussian simulation used only the noise, omitting fitted means and offsets.</summary>
    /// <remarks>A mixed simulation always draws group deviations. For a recorded mixed comparison, see
    /// <see cref="BootstrapRefits.CenteredFit"/> for any preliminary refit after subtracting population means.</remarks>
    public bool NoiseOnly { get; private init; }
    /// <summary>Gets the streams of the refits in replicate order.</summary>
    public PhiloxStreamRange Streams => new(Seed, Operation, Replicates.Count);
    private RandomStreamOperation Operation { get; init; } = RandomStreamOperation.RegressionParametricBootstrap;
    /// <summary>Gets every requested replicate, including failures, in stream order.</summary>
    public IReadOnlyList<ParametricBootstrapReplicate> Replicates { get; }
    /// <summary>Gets the number of failed simulations, refits or comparisons.</summary>
    public int Failed { get; }
    /// <summary>Counts successful simulations with a statistic at least as large as the observed one, including numerical ties.</summary>
    public int Extreme { get; }
    /// <summary>Gets the plus-one Monte Carlo p-value, or NaN if any replicate failed.</summary>
    /// <remarks>
    /// <para>
    /// For B simulations and E extreme statistics, the estimate is <c>(E + 1) / (B + 1)</c>. Including
    /// the observed result prevents a reported probability of zero when none of the simulations is as extreme.
    /// If simulations fail, the two bounds describe how their unknown outcomes could affect this calculation.
    /// </para>
    /// This is equation 18 of <see href="https://doi.org/10.18637/jss.v059.i09">Halekoh and Højsgaard (2014)</see>.
    /// </remarks>
    public double PValue => Failed == 0 ? LowerBound : double.NaN;
    /// <summary>Gets the p-value if no failed replicate was extreme.</summary>
    public double LowerBound => (Extreme + 1.0) / (Replicates.Count + 1.0);
    /// <summary>Gets the p-value if every failed replicate was extreme.</summary>
    public double UpperBound => (Extreme + Failed + 1.0) / (Replicates.Count + 1.0);

    /// <summary>Simulates from the restricted fit and refits both models to each shared response.</summary>
    /// <remarks>
    /// Fixed designs, offsets and trial counts are retained. Gaussian noise uses the reduced residual
    /// standard deviation. If the means or the offsets are so large that rounding could change the test, the simulated Gaussian
    /// responses are the noise alone, without either. The observed F then comes from the response less both. F does not depend
    /// on the means of the reduced model.
    /// Each replicate uses its own Philox stream. Both refits use the default controls.
    /// See section 5 of <see href="https://doi.org/10.18637/jss.v059.i09">Halekoh and Højsgaard (2014)</see> for the method and the
    /// p-value, and section 3 of <see href="https://doi.org/10.22004/ag.econ.273466">MacKinnon
    /// (2006)</see> for the Gaussian responses.
    /// </remarks>
    /// <exception cref="OperationCanceledException">
    /// The caller canceled the run. The method waits for active refits to stop before it throws.
    /// </exception>
    /// <param name="reduced">Smaller fitted model, obtained by removing terms from the larger specification.</param>
    /// <param name="full">Larger fitted model with the same training observations and offsets.</param>
    /// <param name="replicates">Positive number of new responses to simulate.</param>
    /// <param name="seed">Seed for reproducing the simulated responses.</param>
    /// <param name="maxDegreeOfParallelism">Worker limit, or −1 for the default.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="ArgumentException">The fits are incompatible or the reduction is not strict.</exception>
    /// <exception cref="InvalidOperationException">Training rows are unavailable or the observed comparison
    /// or simulation scale is unusable.</exception>
    /// <example>
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    /// using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;
    ///
    /// var x = Series.Create([0d, 1, 2, 3, 4], name: "x");
    /// var y = Series.Create([1d, 3, 2, 6, 8], name: "y");
    /// var spec = Gaussian(y).On(Intercept + x);
    /// var large = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
    /// var reduced = spec.Without(large.Schema.Term("x"));
    /// var small = GeneralizedLinearModel.FitGaussian(reduced).GetFitOrThrow();
    /// var test = ParametricBootstrapTest.Compare(small, large, replicates: 999, seed: 17);
    /// double p = test.PValue; // (test.Extreme + 1) / 1000.0 if every simulation succeeds
    /// </code>
    /// </example>
    // The other overload compares mixed-model fits. No fit is of both types, so a call can match only one of them.
#pragma warning disable RS0026 // Do not add multiple public overloads with optional parameters
    public static ParametricBootstrapTest Compare(RegressionFit reduced, RegressionFit full, int replicates,
        ulong seed, int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default)
#pragma warning restore RS0026
        => CompareCore(reduced, full, replicates, seed, maxDegreeOfParallelism, null, null, cancellationToken);

    /// <summary>Runs the fixed bootstrap with separate controls and ordered records for the two models.</summary>
    /// <remarks>Supply both sets of replacement controls only for <see cref="RefitPolicy.Explicit"/>.</remarks>
    /// <exception cref="OperationCanceledException">The caller canceled the run. No partial records are returned.</exception>
    public static ParametricBootstrapTest CompareRecorded(RegressionFit reduced, RegressionFit full, int replicates,
        ulong seed, RefitPolicy policy, CountFitOptions? reducedOptions = null, CountFitOptions? fullOptions = null,
        int maxDegreeOfParallelism = -1, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return CompareCore(reduced, full, replicates, seed, maxDegreeOfParallelism,
            BootstrapRefits.Resolve(reduced, policy, reducedOptions, replicates),
            BootstrapRefits.Resolve(full, policy, fullOptions, replicates), cancellationToken);
    }

    internal static ParametricBootstrapTest CompareCore(RegressionFit reduced, RegressionFit full, int replicates,
        ulong seed, int maxDegreeOfParallelism, BootstrapRefits? reducedRefits, BootstrapRefits? fullRefits,
        CancellationToken cancellationToken, Action<FitTrial>? trialStarted = null)
    {
        ArgumentNullException.ThrowIfNull(reduced);
        ArgumentNullException.ThrowIfNull(full);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(replicates);
        ReplicateLoop.ValidateWorkers(maxDegreeOfParallelism);
        cancellationToken.ThrowIfCancellationRequested();
        var observed = reduced is GaussianFit small && full is GaussianFit large
            ? large.CompareNested(small).Statistic : CompareStatistic(reduced, full);
        if (reduced is GaussianFit { LosesMeans: true })
        {
            // The fits subtracted the offsets from the response, and that can round as much as the means do.
            var residuals = RegressionFit.SubtractMeans(reduced.Specification, reduced.Coefficients);
            observed = CompareStatistic(FitResiduals(reduced.Specification), FitResiduals(full.Specification));

            RegressionFit FitResiduals(RegressionSpec spec)
            {
                cancellationToken.ThrowIfCancellationRequested();
                return GeneralizedLinearModel.Fit(spec.WithResponse(residuals, offset: null), cancellationToken).GetFitOrThrow();
            }
        }

        if (!double.IsFinite(observed) || (reduced is GaussianFit gaussian &&
            (!(gaussian.ResidualStandardDeviation > 0) || !double.IsFinite(gaussian.ResidualStandardDeviation))))
        {
            throw new InvalidOperationException("A finite statistic and a usable simulation scale are required.");
        }

        if (reduced is PoissonFit && reduced.FittedValues.ContainsAnyExceptInRange(0.0, (double)int.MaxValue))
        {
            throw new InvalidOperationException("The expected count exceeds the supported simulation range.");
        }

        // If the means are too large, a simulated response could not hold the digits that the test needs. A model without an
        // intercept can also have large terms that cancel in the means.
        var noiseOnly = reduced is GaussianFit { IsCorrected: true } or GaussianFit { LosesMeans: true } ||
            full is GaussianFit { IsCorrected: true };
        var results = new ParametricBootstrapReplicate[replicates];
        var cancellation = new FitCancellation(cancellationToken, trialStarted);
        ReplicateLoop.Run(replicates, maxDegreeOfParallelism, () => results, (i, results) =>
        {
            // Use a separate seed domain from inference and an independent child per replicate.
            var rng = PhiloxStreams.Create(seed, RandomStreamOperation.RegressionParametricBootstrap, job: i);
            results[i] = Refit(reduced, full.Specification, rng, noiseOnly, reducedRefits, fullRefits, i, cancellation);
        }, finish: null, progress: null, cancellationToken);
        return new ParametricBootstrapTest(observed, seed, results)
        {
            ReducedRefits = reducedRefits,
            FullRefits = fullRefits,
            NoiseOnly = noiseOnly,
        };
    }

    private static double CompareStatistic(RegressionFit reduced, RegressionFit full) =>
        reduced is GaussianFit small && full is GaussianFit large
            ? large.CompareSimulated(small).Statistic
            : LikelihoodRatioTest.Compare(reduced, full).Statistic;

    private static ParametricBootstrapReplicate Refit(RegressionFit reduced, RegressionSpec full, IRandomSource rng,
        bool noiseOnly, BootstrapRefits? reducedRefits, BootstrapRefits? fullRefits, int index, FitCancellation cancellation)
    {
        FitStatus? small = null;
        FitStatus? large = null;
        try
        {
            var spec = reduced.Specification;
            var response = Simulate(spec.Response, noiseOnly ? new double[reduced.ObservationCount] : reduced.FittedValues,
                reduced is GaussianFit gaussian ? gaussian.ResidualStandardDeviation : 1, rng, cancellation);
            var offset = noiseOnly ? null : spec.Offset;
            var a = BootstrapRefits.Fit(spec.WithResponse(response, offset), noiseOnly, false, reducedRefits, index,
                cancellation, checkColumns: false);
            small = a.Status;
            cancellation.Check();
            var b = BootstrapRefits.Fit(full.WithResponse(response, offset), noiseOnly, false, fullRefits, index,
                cancellation, checkColumns: false);
            large = b.Status;
            if (a.Value is RegressionFit first && b.Value is RegressionFit second)
            {
                try
                {
                    return new(small, large, CompareStatistic(first, second));
                }
                catch (InvalidOperationException)
                {
                    // Zero residual variance or a negative deviance improvement precludes comparison.
                }
            }
        }
        catch (ArithmeticException)
        {
            // Keep the replicate in its original slot if the draw or refit overflowed.
        }

        return new(small, large, double.NaN);
    }

    private static Response Simulate(Response response, ReadOnlySpan<double> means, double scale, IRandomSource rng,
        FitCancellation cancellation)
    {
        if (response is GaussianResponse)
        {
            var values = new double[means.Length];
            for (var i = 0; i < values.Length; i++)
            {
                cancellation.CheckRow(i);
                values[i] = Math.FusedMultiplyAdd(scale,
                    NormalDistribution.Standard.Sample(rng), means[i]);
                if (!double.IsFinite(values[i]))
                {
                    throw new OverflowException("Simulated Gaussian response overflowed.");
                }
            }

            return Response.Gaussian(Series.Create(values, name: response.Name));
        }

        var counts = new int[means.Length];
        if (response is BinomialResponse binomial)
        {
            for (var i = 0; i < counts.Length; i++)
            {
                cancellation.CheckRow(i);
                counts[i] = rng.NextBinomial(binomial.Trials[i], means[i]);
            }

            var successes = Series.Create(counts, name: response.Name);
            return binomial.TrialsName is null ? Response.Binomial(successes, binomial.Trials[0])
                : Response.Binomial(successes, Series.Create(binomial.Trials.ToArray(), name: binomial.TrialsName));
        }

        for (var i = 0; i < counts.Length; i++)
        {
            cancellation.CheckRow(i);
            counts[i] = rng.NextPoisson(means[i]);
        }

        return Response.Poisson(Series.Create(counts, name: response.Name));
    }
}
