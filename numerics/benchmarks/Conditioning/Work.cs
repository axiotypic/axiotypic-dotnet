// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Numerics.Tensors;
using System.Reflection;
using Axiotypic.Numerics.Benchmarks;
using Axiotypic.Numerics.Conditioning;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Forecasting;
using Axiotypic.Testing;

namespace ConditioningStudy;

/// <summary>One pass over a case. The result only keeps the compiler from removing the work.</summary>
internal sealed record Work(string Group, string Name, Func<object?> Pass);

/// <summary>Elapsed microseconds and allocated bytes for one pass, averaged over a batch.</summary>
internal readonly record struct Batch(string Group, string Name, double Microseconds, double Bytes);

internal static class Works
{
    internal const string Complete = "complete";
    internal const string Updates = "updates";
    internal const string CovarianceOnly = "covariance only";
    internal const string Density = "density";

    internal static readonly (int Periods, bool Gaps)[] Histories =
        [(24, false), (24, true), (60, false), (60, true), (120, false), (120, true), (240, false), (240, true)];

    internal static IEnumerable<Work[]> Repeated()
    {
        foreach (var states in new[] { 1, 2, 4, 12 })
        {
            yield return Stages(states);
        }

        foreach (var (periods, gaps) in Histories)
        {
            var history = ConditioningSequence.Readings(periods, gaps);
            var method = new LocalLevelForecaster(ConditioningSequence.LevelVariance, 1, 100, 1);
            var updates = ScalarUpdates.Record(history, ConditioningSequence.LevelVariance, 1, 100, 1);
            var group = Name("fit", periods, gaps);
            yield return [new(group, Complete, () => method.Filter(history)), new(group, Updates, () => updates.Run())];
        }
    }

    internal static IEnumerable<Work[]> Weighted()
    {
        foreach (var (periods, gaps) in Histories)
        {
            var history = Surprises(periods, gaps);
            var updates = WeightedUpdates(history).Updates;
            var group = Name("weighted", periods, gaps);
            yield return
            [
                new(group, Complete, () => LocalLevelWeighting.Fit(history)),
                new(group, Updates, () => updates.Sum(u => u.Run())),
            ];
        }
    }

    internal static string Name(string kind, int periods, bool gaps) => $"{kind} {periods}{(gaps ? " gaps" : "")}";

    // Every stage starts from the 60 predictions of the case without gaps, whose variances have full significands.
    private static Work[] Stages(int states)
    {
        var inputs = new List<(double[] Mean, NumericMatrix<double> Prior, double Reading)>();
        new ConditioningSequence(states, 60, gaps: false).Run(covarianceOnly: false, (mean, prior, reading) =>
            inputs.Add(((double[])mean.Clone(), ConditioningSequence.Copy(prior), reading)));
        var design = new double[states];
        design[0] = design[^1] = 1;
        double[] noise = [1];
        var densities = inputs.ConvertAll(x => new GaussianConditioning.DensityInput(x.Mean, x.Prior.AsTensorSpan(),
            View(design), View(noise), x.Reading));
        var group = $"stages {states}";
        var works = new List<Work>
        {
            new(group, Complete, () =>
            {
                object? last = null;
                foreach (var (mean, prior, reading) in inputs)
                {
                    last = GaussianConditioning.Linear(mean, prior.AsTensorSpan(), View(design), [0], View(noise),
                        [reading]).Update;
                }

                return last;
            }),
            new(group, CovarianceOnly, () =>
            {
                var sum = 0.0;
                foreach (var (_, prior, _) in inputs)
                {
                    sum += GaussianConditioning.LinearCovariance(prior.AsTensorSpan(), View(design), View(noise))
                        .Covariance[0, 0];
                }

                return sum;
            }),
            new(group, Density, () => densities.Sum(d => d.LogDensity())),
        };
        foreach (var stage in Enum.GetValues<Stage>())
        {
            works.Add(new(group, $"{stage}", () =>
            {
                object? last = null;
                foreach (var (_, prior, _) in inputs)
                {
                    last = GaussianConditioning.RunThrough(stage, prior.AsTensorSpan(), View(design), View(noise));
                }

                return last;
            }));
        }

        // The copy of the library's steps must take the same steps, so compare the bits of the results.
        for (var i = 0; i < inputs.Count; i++)
        {
            var (mean, prior, reading) = inputs[i];
            var update = GaussianConditioning.Linear(mean, prior.AsTensorSpan(), View(design), [0], View(noise),
                [reading]).Update!;
            BenchmarkCheck.Near(update.LogDensity, densities[i].LogDensity(), tolerance: 0);
            var posterior = GaussianConditioning.Posterior(prior.AsTensorSpan(), View(design), View(noise));
            for (var j = 0; j < states * states; j++)
            {
                BenchmarkCheck.Near(update.Covariance[j / states, j % states], posterior[j / states, j % states], 0);
            }
        }

        return [.. works];
    }

    private static ReadOnlyTensorSpan<double> View(double[] row) => new(row, [1, row.Length]);

    // The histories of LocalLevelWeightingTests, which have independent references at 24, 120 and 240 months.
    internal static double[] Surprises(int periods, bool gaps)
    {
        var readings = new double[periods];
        var level = 0;
        long state = 17;
        for (var i = 0; i < periods; i++)
        {
            state = state * 16807 % 2147483647;
            var surprise = (int)(state % 21) - 10;
            readings[i] = gaps && i % 5 == 0 ? double.NaN : level + 10 * surprise;
            level += 3 * surprise;
        }

        return readings;
    }

    // Fit centers the readings, scales them by a power of two and starts with a pilot of 257 passes.
    internal static (double[] Values, LocalLevelUnits Units, LocalLevelProposal Proposal) Prepare(double[] history)
    {
        var known = history.Where(double.IsFinite).ToArray();
        var units = new LocalLevelUnits(known.Min(), Math.ILogB(known.Max() - known.Min()));
        var values = Array.ConvertAll(history, x => units.Center(x, 1));
        return (values, units, new LocalLevelProposal(values, GainPrior.Uniform));
    }

    /// <summary>The updates of each pass of one weighted fit, in order.</summary>
    internal static (int Passes, List<ScalarUpdates> Updates, LocalLevelWeightedFit Fit) WeightedUpdates(
        double[] history)
    {
        var fit = LocalLevelWeighting.Fit(history);
        var (values, _, proposal) = Prepare(history);
        var gains = Enumerable.Range(0, 257).Select(i => double.SinPi(i / 512.0)).Select(x => x * x).ToList();
        foreach (var round in fit.Rounds)
        {
            gains.AddRange(Enumerable.Range(0, round.Count).Select(i => proposal.At((i + 0.5) / round.Count).Gain));
        }

        var updates = gains.ConvertAll(a => ScalarUpdates.Record(values, a * a, 1 - a));
        return (gains.Count, updates, fit);
    }

    private delegate LocalLevelMixture AverageCall(ReadOnlySpan<double> values, LocalLevelProposal proposal, int size,
        int degreesOfFreedom, LocalLevelUnits units);

    /// <summary>The library's own round of weighted draws, which Fit limits to 4,096 settings.</summary>
    internal static LocalLevelMixture Average(double[] history, int settings)
    {
        var average = typeof(LocalLevelWeighting).GetMethod("Average", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<AverageCall>();
        var (values, units, proposal) = Prepare(history);
        return average(values, proposal, settings, history.Count(double.IsFinite) - 1, units);
    }

    /// <summary>Warm up a group together, then time its members in turn so that slow periods affect them all.</summary>
    internal static IEnumerable<Batch> Measure(Work[] works, int rounds, double warmUpMilliseconds,
        double batchMilliseconds)
    {
        var repeats = new int[works.Length];
        var warmUp = Stopwatch.GetTimestamp();
        while (repeats[0] == 0 || Stopwatch.GetElapsedTime(warmUp).TotalMilliseconds < warmUpMilliseconds)
        {
            for (var i = 0; i < works.Length; i++)
            {
                var start = Stopwatch.GetTimestamp();
                var count = 0;
                do
                {
                    GC.KeepAlive(works[i].Pass());
                    count++;
                }
                while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < batchMilliseconds);
                repeats[i] = count;
            }
        }

        for (var round = 0; round < rounds; round++)
        {
            for (var i = 0; i < works.Length; i++)
            {
                var next = (i + round) % works.Length;
                var work = works[next];
                var before = AllocationCounter.Start();
                var start = Stopwatch.GetTimestamp();
                for (var j = 0; j < repeats[next]; j++)
                {
                    GC.KeepAlive(work.Pass());
                }

                var elapsed = Stopwatch.GetElapsedTime(start).TotalMicroseconds;
                var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                yield return new(work.Group, work.Name, elapsed / repeats[next], (double)bytes / repeats[next]);
            }
        }
    }
}

/// <summary>The scalar conditioning calls of one filter pass, without the work of the filter around them.</summary>
internal sealed class ScalarUpdates
{
    private readonly List<(double[] Prior, double[] Noise, double Residual)> _inputs = [];

    internal int Count => _inputs.Count;
    internal double LogDensity { get; private set; }
    internal double Variance { get; private set; }

    // LocalLevelForecaster conditions the smaller of the state and measurement errors. This omits its changes of units,
    // which need variances outside 2^-990 to 2^990. Without a starting level the first reading needs no call.
    internal static ScalarUpdates Record(double[] history, double change, double noise, double? level = null,
        double variance = 0)
    {
        var result = new ScalarUpdates();
        var row = 0;
        for (var i = 0; i < history.Length; i++)
        {
            if (double.IsNaN(history[i]))
            {
                continue;
            }

            var steps = i - row;
            row = i;
            if (level is null)
            {
                (level, variance) = (history[i], noise);
                result.LogDensity = -0.5 * Math.Log(2 * Math.PI);
                continue;
            }

            var prediction = steps == 0 ? variance : Math.FusedMultiplyAdd(steps, change, variance);
            var conditionNoise = noise < prediction;
            var residual = history[i] - level.Value;
            var input = (Prior: new[] { conditionNoise ? noise : prediction },
                Noise: new[] { conditionNoise ? prediction : noise }, residual);
            var update = Condition(input);
            result._inputs.Add(input);
            result.LogDensity += update.LogDensity;
            level = conditionNoise ? history[i] - update.Mean[0] : level + update.Mean[0];
            variance = update.Covariance[0, 0];
        }

        result.Variance = Math.FusedMultiplyAdd(history.Length - 1 - row, change, variance);
        return result;
    }

    internal int RepeatedVariances() =>
        _inputs.Count - _inputs.Select(x => (x.Prior[0], x.Noise[0])).Distinct().Count();

    internal double Run()
    {
        var sum = 0.0;
        foreach (var input in _inputs)
        {
            sum += Condition(input).LogDensity;
        }

        return sum;
    }

    private static GaussianUpdate Condition((double[] Prior, double[] Noise, double Residual) input)
    {
        ReadOnlySpan<double> loading = [1.0];
        return GaussianConditioning.Linear([0.0], new ReadOnlyTensorSpan<double>(input.Prior, [1, 1]),
            new ReadOnlyTensorSpan<double>(loading, [1, 1]), [0], new ReadOnlyTensorSpan<double>(input.Noise, [1, 1]),
            [input.Residual]).Update ?? throw new InvalidOperationException("A recorded update failed.");
    }
}
