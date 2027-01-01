// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Comparison;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.FirstMass;

// One fit, and one line of the results. Early counts the gradients of the first 100 warm-up iterations, before the first change
// of the mass and the search for a step that follows it. Warmup counts all of them, with the searches. Steps counts the gradients after warm-up. Failed has a
// letter for each limit of CheckSampling that the fit missed. Inaccurate has one for each check against a known answer that it
// failed. In a large model only the shared quantities count, and LargestRHat covers the others too. Averages holds the mean and
// the mean square of each known quantity, in the order of the target. The rule uses Bulk and Averages, so a line keeps every digit
// of them.
internal sealed record Row(string Case, string Arm, ulong Seed, long Early, long Warmup, long Steps, int WarmupDivergences,
    double Bulk, double Tail, double RHat, double LargestRHat, int Divergences, int DepthHits, double Bfmi,
    double SmallestMass, double MeanStep, string Failed, string Inaccurate, double[] Averages)
{
    internal const string Header = "case,arm,seed,early,warmup,steps,warmup_divergences,bulk_ess,tail_ess,rhat,largest_rhat,"
        + "divergences,depth_hits,bfmi,smallest_mass,mean_step,failed,inaccurate,averages";

    internal bool Passed => Failed.Length == 0;

    /// <summary>The lowest bulk effective sample size for each gradient after warm-up.</summary>
    internal double Yield => Bulk / Steps;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Case},{Arm},{Seed},{Early},{Warmup},{Steps},{WarmupDivergences},")
        + string.Create(CultureInfo.InvariantCulture, $"{Bulk:R},{Tail:F1},{RHat:F4},{LargestRHat:F4},{Divergences},{DepthHits},{Bfmi:F2},")
        + string.Create(CultureInfo.InvariantCulture, $"{SmallestMass:G3},{MeanStep:G4},{Failed},{Inaccurate},")
        + string.Join(' ', Averages.Select(value => value.ToString("R", CultureInfo.InvariantCulture)));

    // The first line must be the header. In another file it could be a fit, which would be lost.
    internal static Row[] Read(string file)
    {
        string[] lines = File.ReadAllLines(file);
        return lines is [Header, .. var fits] ? [.. fits.Select(Parse)]
            : throw new InvalidDataException($"The first line of '{file}' is not the header of the results.");
    }

    internal static Row Parse(string line)
    {
        var part = line.Split(',');
        return new(part[0], part[1], ulong.Parse(part[2], CultureInfo.InvariantCulture), Whole(part[3]), Whole(part[4]), Whole(part[5]),
            (int)Whole(part[6]), Real(part[7]), Real(part[8]), Real(part[9]), Real(part[10]), (int)Whole(part[11]), (int)Whole(part[12]),
            Real(part[13]), Real(part[14]), Real(part[15]), part[16], part[17],
            [.. part[18].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Real)]);

        static long Whole(string text) => long.Parse(text, CultureInfo.InvariantCulture);
        static double Real(string text) => double.Parse(text, CultureInfo.InvariantCulture);
    }
}

// Runs one fit on one thread, with a counter around the target. Both arms use the same starts and random numbers.
internal static class Fit
{
    internal const string Equal = "equal";
    internal const string Gradient = "gradient";
    private const int Chains = 4;
    private const int FirstWindowEnd = 100;

    internal static Row Run(Case item, string arm, ulong seed)
    {
        var options = new NutsOptions(seed)
        {
            Chains = Chains,
            Warmup = item.Warmup,
            Draws = item.Draws,
            TargetAcceptance = item.Acceptance,
            MaxDegreeOfParallelism = 1,
        };
        var coordinates = item.Model.CoordinateCount;
        var chains = new NutsChain[Chains];
        var (early, warmup, smallest) = (0L, 0L, 1.0);
        try
        {
            for (var i = 0; i < Chains; i++)
            {
                var counter = new Counter(item.Model);
                var integrator = new LeapfrogIntegrator(counter);
                var rng = InferenceStreams.Create(seed, InferenceOperation.Fit, 0, i);
                var start = NutsSampler.DrawStart(counter, integrator, rng, i, null, CancellationToken.None);
                if (arm == Gradient)
                {
                    start = Rescale(start);
                    foreach (var mass in start.Integrator.InverseMass)
                    {
                        smallest = Math.Min(smallest, mass);
                    }
                }

                var before = counter.Calls;
                var window = new FirstWindow(counter);
                var warm = NutsWarmup.RunChain(start, rng, options, MassAdaptationMode.Position, out _, CancellationToken.None,
                    searches: window);
                early += window.Calls - before;
                warmup += counter.Calls - before;
                chains[i] = Sample(warm, rng, options, i);
            }
        }
        catch (InvalidOperationException error)
        {
            Console.Error.WriteLine($"{item.Name} {arm} {seed}: {error.Message}");
            return new(item.Name, arm, seed, early, warmup, 0, 0, double.NaN, double.NaN, double.NaN, double.NaN, 0, 0, double.NaN,
                smallest, double.NaN, "X", "", []);
        }

        var diagnostics = chains.SelectMany(chain => chain.Diagnostics.ToArray()).ToArray();
        var divergences = diagnostics.Count(d => d.Termination == NutsTermination.Divergence);
        var depthHits = diagnostics.Count(d => d.Termination == NutsTermination.MaximumDepth);
        var bfmi = chains.Min(chain => Bfmi([.. chain.Diagnostics.ToArray().Select(d => d.Energy)]));
        var (bulk, tail, rhat, largest) = (double.PositiveInfinity, double.PositiveInfinity, 0.0, 0.0);
        var (failed, inaccurate) = ("", "");
        double[] averages = [];
        if (item.Shared.Length > 0)
        {
            // CheckSampling judges each parameter on its declared scale. A transformation can change R-hat even if it keeps the
            // order, because R-hat also ranks the distances from the median.
            var ranks = new RankDiagnostics[coordinates];
            foreach (var parameter in item.Model.Parameters)
            {
                for (var element = 0; element < parameter.Length; element++)
                {
                    var j = parameter.Offset + element;
                    ranks[j] = ChainDiagnostics.EvaluateRanks(Series(chains, j, parameter.TransformAt(element)));
                }
            }

            foreach (var (_, j) in item.Shared)
            {
                Add(ranks[j]);
            }

            largest = ranks.Max(rank => rank.RankNormalizedRHat);
            failed = (divergences > 0 ? "D" : "") + (depthHits > 0 ? "M" : "") + (rhat <= 1.01 ? "" : "R")
                + (bulk >= 400 ? "" : "B") + (tail >= 400 ? "" : "T") + (bfmi >= 0.3 ? "" : "E");
        }
        else
        {
            var posterior = new NutsSample(options, coordinates, chains, item.Model).ToPosterior();
            var check = posterior.CheckSampling();
            failed = string.Concat(check.Findings.Select(finding => finding.Diagnostic).Distinct().Order().Select(Letter)) + (check.Unavailable.Count > 0 ? "U" : "");
            foreach (var quantity in posterior.Quantities)
            {
                Add(ChainDiagnostics.EvaluateRanks(quantity.Variable.ByChain(quantity.Element)));
            }

            largest = rhat;
            if (item.Known is { } known)
            {
                Score[] scores = [.. known.Quantities.Select(quantity => Score.Measure(quantity, posterior[quantity.Name].ByChain()))];
                inaccurate = (scores.All(score => score.Mean.Passes) ? "" : "M") + (scores.All(score => score.MeanSquare.Passes) ? "" : "S")
                    + (scores.All(score => score.Tails is not { Passes: false }) ? "" : "T");
                averages = [.. scores.SelectMany(score => new[] { score.Mean.Estimate, score.MeanSquare.Estimate })];
            }
        }

        return new(item.Name, arm, seed, early, warmup, diagnostics.Sum(d => (long)d.LeapfrogSteps), chains.Sum(chain => chain.WarmupDivergences),
            bulk, tail, rhat, largest, divergences, depthHits, bfmi, smallest, Math.Exp(chains.Average(chain => Math.Log(chain.StepSize))),
            failed, inaccurate, averages);

        void Add(RankDiagnostics rank)
        {
            bulk = Math.Min(bulk, rank.BulkEffectiveSampleSize);
            tail = Math.Min(tail, rank.TailEffectiveSampleSize);
            rhat = Math.Max(rhat, rank.RankNormalizedRHat);
        }

        static string Letter(SamplingDiagnostic diagnostic) => diagnostic switch
        {
            SamplingDiagnostic.Divergences => "D",
            SamplingDiagnostic.MaximumDepthHits => "M",
            SamplingDiagnostic.Ebfmi => "E",
            SamplingDiagnostic.RankNormalizedRHat => "R",
            SamplingDiagnostic.BulkEffectiveSampleSize => "B",
            _ => "T",
        };
    }

    // A coordinate with a normal density of variance v has a gradient near 1/v at a distance of 1 from its center. The state
    // keeps its density and gradient, so this needs no evaluation.
    private static LeapfrogState Rescale(LeapfrogState start)
    {
        var mass = new double[start.Gradient.Length];
        for (var j = 0; j < mass.Length; j++)
        {
            mass[j] = Math.Min(1, 1 / Math.Abs(start.Gradient[j]));
        }

        return start.Integrator.WithInverseMass(mass).WithMomentum(start, new double[mass.Length]);
    }

    private static NutsChain Sample(NutsWarmupResult warm, Philox rng, NutsOptions options, int chain)
    {
        var state = warm.State;
        var workspace = new NutsWorkspace(warm.Trajectory.Integrator, options.MaxDepth);
        var diagnostics = new NutsDrawDiagnostics[options.Draws];
        var coordinates = state.Position.Length;
        var values = new double[options.Draws * coordinates];
        for (var draw = 0; draw < options.Draws; draw++)
        {
            var next = warm.Trajectory.Transition(state, rng, workspace, CancellationToken.None);
            state = next.State;
            state.Position.CopyTo(values.AsSpan(draw * coordinates));
            diagnostics[draw] = new(state.LogDensity, state.Hamiltonian, next.Termination, next.Depth, next.LeapfrogSteps,
                next.MeanAcceptance, next.MaximumEnergyIncrease);
        }

        return new(chain, values, diagnostics, warm);
    }

    private static double[][] Series(NutsChain[] chains, int coordinate, ParameterTransform transform)
    {
        Func<double, double> declare = transform switch
        {
            ParameterTransform.Identity => value => value,
            ParameterTransform.Log => Math.Exp,
            _ => throw new ArgumentException($"The large models have no parameter with the transform {transform}."),
        };
        return [.. chains.Select(chain => Enumerable.Range(0, chain.Diagnostics.Length).Select(draw => declare(chain.Position(draw)[coordinate])).ToArray())];
    }

    // Notes the count before the first change of the mass. The sampler evaluates the state once more before that search starts.
    private sealed class FirstWindow(Counter counter) : IStepSearchObserver
    {
        internal long Calls { get; private set; }

        public void Starting(int iteration)
        {
            if (iteration == FirstWindowEnd)
            {
                Calls = counter.Calls - 1;
            }
        }

        public void Finished()
        {
        }
    }

    private static double Bfmi(double[] energy)
    {
        var mean = energy.Average();
        return energy.Zip(energy.Skip(1), (a, b) => (b - a) * (b - a)).Sum() / energy.Sum(e => (e - mean) * (e - mean));
    }
}
