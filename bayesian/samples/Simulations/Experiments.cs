// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian.Samples.Simulations;

internal static class Experiments
{
    internal const ulong Seed = 718000;
    internal const int Bins = 5;
    internal const int CalibrationCount = 1000;
    internal const int RecoveryCount = 256;

    internal static Job[] Plan(bool full, int attempts = 1) =>
        Schedule.Plan(Seed, full ? RecoveryCount : 16, full ? CalibrationCount : 20, full ? 32 : 4,
            Generator.Generate, attempts);

    internal static Result[] Run(Job[] jobs, Func<int, int, bool, bool, Model> rate,
        Func<int[], int[], bool, Model> tutoring, CancellationToken token)
    {
        return Schedule.Run(jobs, Math.Min(4, Environment.ProcessorCount), false, Fit, token);

        Estimate Fit(Job job, CancellationToken cancellationToken)
        {
            var data = job.Data;
            var candidate = job.Id.Candidate;
            var model = candidate is Candidate.Straight or Candidate.Flexible
                ? tutoring([.. data.Successes], [.. data.Trials], candidate == Candidate.Flexible)
                : rate(data.Successes[0], data.Trials[0], candidate == Candidate.IgnoreData, candidate == Candidate.OmitJacobian);
            return Extract(job, model, cancellationToken);
        }
    }

    internal static Estimate Extract(Job job, Model model, CancellationToken token)
    {
        var run = NutsSampler.SampleRecorded(model.Compile(), job.Options, cancellationToken: token);
        if (!run.Succeeded)
        {
            throw new InvalidOperationException("Sampling failed.", run.Failure);
        }

        var fit = run.Sample!.ToPosterior(token);
        var check = fit.CheckSampling(null, token);
        var findings = string.Join(Environment.NewLine, check.Findings.Select(x => x.ToString())
            .Concat(check.Unavailable.Select(x => x.ToString())));
        var data = job.Data;
        var tutoring = !data.Probabilities.IsDefault;
        var variable = fit[tutoring ? "gain" : "p"];
        var summary = variable.Summary(0, 0.9, token);
        if (!double.IsFinite(summary.Mean) || !double.IsFinite(summary.Lower) || !double.IsFinite(summary.Upper))
        {
            throw new InvalidOperationException("Invalid posterior estimate.");
        }

        token.ThrowIfCancellationRequested();
        if (tutoring)
        {
            var sum = 0.0;
            for (var i = 0; i < data.Probabilities.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var error = fit["q"].Draws(i).Average() - data.Probabilities[i];
                sum += error * error;
            }

            if (!double.IsFinite(sum))
            {
                throw new InvalidOperationException("Invalid predictive error.");
            }

            return new(summary, findings, PredictionError: Math.Sqrt(sum / data.Probabilities.Length));
        }

        if (job.Id.Scenario != Scenario.Calibration)
        {
            return new(summary, findings);
        }

        // Inspect dependence on the full chains. Use just one draw per independent
        // chain for ranks, even when the estimated effective sample size is large.
        if (!double.IsFinite(summary.RankNormalizedRHat) || !(summary.BulkEffectiveSampleSize > 0)
            || job.Options.Chains != Bins - 1)
        {
            throw new InvalidOperationException("Cannot check dependence or form the declared ranks.");
        }

        var draws = variable.Draws();
        var last = new double[job.Options.Chains];
        for (var chain = 0; chain < last.Length; chain++)
        {
            last[chain] = draws[((chain + 1) * job.Options.Draws) - 1];
        }

        return new(summary, findings, Rank(data.Truth, last, job.ParameterTies),
            Rank(LogLikelihood(data.Truth), [.. last.Select(LogLikelihood)], job.LikelihoodTies));

        // Evaluate the same discrepancy even when a candidate ignored the data.
        double LogLikelihood(double p) =>
            (data.Successes[0] * Math.Log(p)) + ((data.Trials[0] - data.Successes[0]) * Math.Log(1 - p));
    }

    internal static int Rank(double truth, double[] draws, ulong seed)
    {
        if (!double.IsFinite(truth) || !draws.All(double.IsFinite))
        {
            throw new InvalidOperationException("Invalid rank.");
        }

        var less = draws.Count(x => x < truth);
        var equal = draws.Count(x => x == truth);
        return less + new Philox(seed).NextInt32(equal + 1);
    }

    internal static (int Lower, int Upper) Limits(int datasets)
    {
        // Exact marginal quantiles and a union bound over both tails, five bins,
        // two quantities and three candidates. No independence between tests needed.
        const double tail = 0.001 / (2 * Bins * 2 * 3);
        var count = new BinomialDistribution(datasets, 1.0 / Bins);
        return (count.Quantile(tail), count.Quantile(1 - tail));
    }

    internal static int[] Histogram(IEnumerable<int> ranks)
    {
        var bins = new int[Bins];
        foreach (var rank in ranks)
        {
            bins[rank]++;
        }

        return bins;
    }

    internal static (double Bias, double Width, double Coverage) Exact(double truth, int trials)
    {
        var counts = new BinomialDistribution(trials, truth);
        double bias = 0, width = 0, coverage = 0;
        for (var k = 0; k <= trials; k++)
        {
            var probability = counts.Probability(k);
            var posterior = new BetaDistribution(2 + k, 6 + trials - k);
            var lower = posterior.Quantile(0.05);
            var upper = posterior.Quantile(0.95);
            bias += probability * (posterior.Mean - truth);
            width += probability * (upper - lower);
            if (lower <= truth && truth <= upper)
            {
                coverage += probability;
            }
        }

        return (bias, width, coverage);
    }
}
