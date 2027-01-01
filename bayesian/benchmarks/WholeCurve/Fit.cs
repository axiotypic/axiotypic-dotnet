// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian.WholeCurve;

/// <summary>One fit, judged on the quantities of the present form. One line of the results.</summary>
// Failed holds one letter for each kind of check that the shared quantities failed. FailedAll does the same for every value in the
// fit, which adds the groups and what the form samples. Worst is the shared quantity with the lowest effective sample size. A
// spread is the posterior standard deviation of the level or slope of the whole curve over that of the original. A correlation is
// between the original level or slope and the part that the curve holds. DensityDifference is the largest over 100 draws.
internal sealed record Row(string Model, string Form, ulong Seed, int Coordinates, long WarmupSteps, long DrawSteps, int Divergences,
    int DepthHits, string Failed, string FailedAll, double RHat, double Bulk, double Tail, double Bfmi, string Worst,
    double Level, double LevelError, double Slope, double SlopeError, double LevelSpread, double SlopeSpread,
    double LevelCorrelation, double SlopeCorrelation, double DensityDifference)
{
    internal static string Header => "model,form,seed,coordinates,warmup_steps,draw_steps,divergences,depth_hits,failed,failed_all,"
        + "rhat,bulk_ess,tail_ess,bfmi,worst,level,level_mcse,slope,slope_mcse,level_spread,slope_spread,level_correlation,"
        + "slope_correlation,density_difference";

    /// <summary>The lower of the bulk and the tail effective sample size.</summary>
    internal double Ess => Math.Min(Bulk, Tail);

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Model},{Form},{Seed},{Coordinates},{WarmupSteps},{DrawSteps},")
        + string.Create(CultureInfo.InvariantCulture, $"{Divergences},{DepthHits},{Failed},{FailedAll},{RHat:F4},{Bulk:F1},{Tail:F1},{Bfmi:F3},{Worst},")
        + string.Create(CultureInfo.InvariantCulture, $"{Level:G8},{LevelError:G4},{Slope:G8},{SlopeError:G4},{LevelSpread:G4},{SlopeSpread:G4},")
        + string.Create(CultureInfo.InvariantCulture, $"{LevelCorrelation:F4},{SlopeCorrelation:F4},{DensityDifference:E1}");

    internal static Row Parse(string line)
    {
        var part = line.Split(',');
        return new(part[0], part[1], ulong.Parse(part[2], CultureInfo.InvariantCulture), Whole(part[3]), Whole(part[4]), Whole(part[5]), Whole(part[6]),
            Whole(part[7]), part[8], part[9], Real(part[10]), Real(part[11]), Real(part[12]), Real(part[13]), part[14], Real(part[15]), Real(part[16]),
            Real(part[17]), Real(part[18]), Real(part[19]), Real(part[20]), Real(part[21]), Real(part[22]), Real(part[23]));

        static int Whole(string text) => int.Parse(text, CultureInfo.InvariantCulture);
        static double Real(string text) => double.Parse(text, CultureInfo.InvariantCulture);
    }
}

internal static class Fit
{
    private const int DensityDraws = 100;

    internal static NutsOptions Options(ulong seed) => new(seed) { Warmup = 1000, Draws = 1000, TargetAcceptance = 0.9, MaxDegreeOfParallelism = 1 };

    internal static Row Run(string name, string form, ulong seed)
    {
        var problem = Problem.Create(name, form, seed);
        var target = problem.Model.Compile();
        var run = NutsSampler.SampleRecorded(target, Options(seed));
        var sample = run.Sample ?? throw new InvalidOperationException($"The fit of '{name}' failed.", run.Failure);
        var fit = sample.ToPosterior();
        var shared = fit.Keep(problem.Checked);
        var quantities = problem.Checked.SelectMany(variable => Enumerable.Range(0, fit[variable].Length).Select(i => fit[variable].Summary(i))).ToArray();
        var worst = quantities.MinBy(value => Math.Min(value.BulkEffectiveSampleSize, value.TailEffectiveSampleSize))!;
        var level = fit[problem.Line[0]].Summary();
        var slope = problem.Line.Length > 1 ? fit[problem.Line[1]].Summary() : null;
        var (levelSpread, levelCorrelation) = Relation(fit, problem, 0);
        var (slopeSpread, slopeCorrelation) = Relation(fit, problem, 1);
        return new(name, form, seed, target.CoordinateCount, run.Record.Chains.Sum(chain => chain.Warmup!.LeapfrogSteps),
            sample.Chains.Sum(Steps), fit.Divergences, fit.MaximumDepthHits, Failures(shared.CheckSampling()), Failures(fit.CheckSampling()),
            quantities.Max(value => value.RankNormalizedRHat), quantities.Min(value => value.BulkEffectiveSampleSize),
            quantities.Min(value => value.TailEffectiveSampleSize), Enumerable.Range(0, fit.Chains).Min(fit.Ebfmi), worst.Name.Replace(',', ';'),
            level.Mean, level.MonteCarloStandardError, slope?.Mean ?? double.NaN, slope?.MonteCarloStandardError ?? double.NaN,
            levelSpread, slopeSpread, levelCorrelation, slopeCorrelation, Difference(name, form, seed, target, sample, fit));

        static long Steps(NutsChain chain)
        {
            var total = 0L;
            foreach (var draw in chain.Diagnostics)
            {
                total += draw.LeapfrogSteps;
            }

            return total;
        }
    }

    /// <summary>The largest relative difference in log density between the forms, at 100 draws of a short fit of each form.</summary>
    internal static double LargestDifference(string name, ulong seed) => Problem.Forms.Max(form =>
    {
        var target = Problem.Create(name, form, seed).Model.Compile();
        var sample = NutsSampler.Sample(target, Options(seed) with { Warmup = 100, Draws = DensityDraws });
        return Difference(name, form, seed, target, sample, sample.ToPosterior());
    });

    /// <summary>The microseconds that one gradient takes in each form, and their ratio. Each is a median of 25 batches.</summary>
    internal static (double Present, double Whole, double Ratio) Time(string name)
    {
        const int Batches = 25;
        CompiledModel[] targets = [.. Problem.Forms.Select(form => Problem.Create(name, form, 1).Model.Compile())];
        double[][] positions = [.. targets.Select(target => Enumerable.Range(0, target.CoordinateCount).Select(i => 0.1 * Math.Sin(i + 1)).ToArray())];
        double[][] gradients = [.. targets.Select(target => new double[target.CoordinateCount])];

        // The first rounds let the JIT finish. Then the two forms take turns, so that both see the same machine.
        for (var round = 0; round < 6; round++)
        {
            _ = Batch(0, 3000);
            _ = Batch(1, 3000);
            Thread.Sleep(50);
        }

        var count = Math.Max(20, (int)(40_000 / Batch(0, 200)));
        var times = Enumerable.Range(0, Batches).Select(_ => (Present: Batch(0, count), Whole: Batch(1, count))).ToArray();
        return (Median(times.Select(time => time.Present)), Median(times.Select(time => time.Whole)), Median(times.Select(time => time.Whole / time.Present)));

        double Batch(int form, int evaluations)
        {
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < evaluations; i++)
            {
                _ = targets[form].Evaluate(positions[form], gradients[form]);
            }

            return Stopwatch.GetElapsedTime(start).TotalMicroseconds / evaluations;
        }

        static double Median(IEnumerable<double> values) => values.Order().ElementAt(Batches / 2);
    }

    // Evaluates the other form at the same values as this one. The fit holds what both forms call the level and the slope, so the
    // position of the other form comes from the draws and not from another formula.
    private static double Difference(string name, string form, ulong seed, CompiledModel target, NutsSample sample, Posterior fit)
    {
        var other = Problem.Create(name, form == Problem.Whole ? Problem.Present : Problem.Whole, seed).Model.Compile();
        var position = new double[other.CoordinateCount];
        var gradient = new double[other.CoordinateCount];
        var largest = 0.0;
        for (var i = 0; i < DensityDraws; i++)
        {
            var chain = i % sample.Chains.Count;
            var draw = i * fit.Draws / DensityDraws;
            var positions = sample.Chains[chain].Positions;
            foreach (var parameter in other.Parameters)
            {
                var same = target.Parameters.FirstOrDefault(entry => entry.Name == parameter.Name);
                for (var j = 0; j < parameter.Length; j++)
                {
                    position[parameter.Offset + j] = same is not null ? positions[draw, same.Offset + j]
                        : Coordinate(parameter, fit[parameter.Name].ByChain()[chain][draw]);
                }
            }

            var expected = sample.Chains[chain].Diagnostics[draw].LogDensity;
            largest = Math.Max(largest, Math.Abs(other.Evaluate(position, gradient) - expected) / Math.Abs(expected));
        }

        return largest;
    }

    private static double Coordinate(ModelParameter parameter, double value) => parameter.Transform switch
    {
        ParameterTransform.Identity => value,
        ParameterTransform.Logit => Math.Log(value) - Math.Log(1 - value),
        _ => throw new InvalidOperationException($"No rule for the coordinate of '{parameter.Name}'."),
    };

    // How closely the posterior fixes the level or slope of the whole curve, against the original one. A small ratio means that the
    // original one trades off against the part that the curve holds, and then their correlation is close to -1.
    private static (double Spread, double Correlation) Relation(Posterior fit, Problem problem, int index)
    {
        if (index >= problem.Line.Length)
        {
            return (double.NaN, double.NaN);
        }

        var original = fit[problem.Line[index]].Draws();
        var whole = fit[index == 0 ? Problem.WholeLevel : Problem.WholeSlope].Draws();
        double[] part = [.. whole.Zip(original, (all, line) => all - line)];
        return (Deviation(whole) / Deviation(original), Covariance(original, part) / (Deviation(original) * Deviation(part)));
    }

    private static double Deviation(double[] values) => Math.Sqrt(Covariance(values, values));

    private static double Covariance(double[] first, double[] second)
    {
        var (a, b) = (first.Average(), second.Average());
        return first.Zip(second, (x, y) => (x - a) * (y - b)).Sum() / (first.Length - 1);
    }

    // One letter for each kind of finding, or nothing if the fit passed.
    private static string Failures(SamplingCheck check) => string.Concat(check.Findings.Select(finding => finding.Diagnostic).Distinct().Order()
        .Select(diagnostic => diagnostic switch
        {
            SamplingDiagnostic.Divergences => 'D',
            SamplingDiagnostic.MaximumDepthHits => 'M',
            SamplingDiagnostic.RankNormalizedRHat => 'R',
            SamplingDiagnostic.BulkEffectiveSampleSize => 'B',
            SamplingDiagnostic.TailEffectiveSampleSize => 'T',
            _ => 'E',
        })) + (check.Unavailable.Count > 0 ? "U" : "");
}
