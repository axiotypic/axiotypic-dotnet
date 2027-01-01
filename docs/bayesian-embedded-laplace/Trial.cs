#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:property PublishAot=false
#:project ../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include RowLikelihood.cs
#:include HiddenPrior.cs
#:include EmbeddedLaplace.cs
#:include Cases.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using EmbeddedLaplaceTrial;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Here())!, "..", ".."));

// Each command prints rows for one of the CSV files. Run only one at a time, because each fit uses every processor.
switch (args)
{
    case ["check"]:
        foreach (var name in Case.Names)
        {
            var fitted = Case.Create(name, root).Build(Form.Embedded);
            var check = fitted.Model.CheckDerivatives(20, seed: 1);
            Console.WriteLine($"{name}: derivatives agree: {check.Passed}, searches {fitted.Term!.Searches}, failed {fitted.Term.Failures}");
        }

        break;
    case ["accuracy", var name, .. var rest]:
        Accuracy(name, rest.Length == 0 ? 1 : int.Parse(rest[0], CultureInfo.InvariantCulture),
            rest.Length < 2 ? 10_000 : int.Parse(rest[1], CultureInfo.InvariantCulture));
        break;
    case ["times", var name, .. var rest]:
        var target = rest.Where(value => value.StartsWith("0.", StringComparison.Ordinal)).ToArray();
        var seeds = rest.Except(target).Where(value => char.IsDigit(value[0])).ToArray();
        Times(name, [.. rest.Except(target).Except(seeds).Select(Enum.Parse<Form>)],
            Array.ConvertAll(seeds, seed => ulong.Parse(seed, CultureInfo.InvariantCulture)),
            target is [var value] ? double.Parse(value, CultureInfo.InvariantCulture) : new NutsOptions(1).TargetAcceptance);
        break;
    default:
        throw new ArgumentException(
            "Use check, accuracy <case> [<dataset>] [<draws>] or times <case> [<form> ...] [<seed> ...] [<target acceptance>].");
}

// Compares long runs of each form with a long run of NUTS on all the values. The reference takes shorter steps than the
// default, because the default gives divergences for some curves. The verdicts follow the rules in the README. Rows for a
// setting go to accuracy.csv. Rows that start with "hidden" after the form go to hidden.csv. They hold the average gap over
// the hidden values, then the median and the largest size of a gap.
void Accuracy(string name, int dataset, int draws)
{
    var item = Case.Create(name, root, dataset);
    var warmup = Math.Min(1000, draws / 2);
    var reference = Run(item, item.Forms[1], new NutsOptions(1001) { Warmup = warmup, Draws = draws, TargetAcceptance = 0.99 });
    foreach (var form in item.Forms.Where(form => form != item.Forms[1]))
    {
        var other = Run(item, form, new NutsOptions(2001) { Warmup = warmup, Draws = draws });
        foreach (var setting in item.Settings)
        {
            var (a, b) = (reference.Fit[setting].Summary(), other.Fit[setting].Summary());
            var error = Math.Sqrt(Math.Pow(a.MonteCarloStandardError, 2) + Math.Pow(b.MonteCarloStandardError, 2)) / a.StandardDeviation;
            var (gap, ratio) = ((b.Mean - a.Mean) / a.StandardDeviation, b.StandardDeviation / a.StandardDeviation);

            // The simulation error of a standard deviation, as for normal draws.
            var ratioError = Math.Sqrt((0.5 / a.BulkEffectiveSampleSize) + (0.5 / b.BulkEffectiveSampleSize));
            var reliable = Findings(reference.Fit) == "passed";
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{name},{dataset},{draws},{form},{setting},{a.Mean:G6},{a.StandardDeviation:G6},{b.Mean:G6},{b.StandardDeviation:G6},{gap:F4},{error:F4},{Verdict(gap, error, reliable)},{ratio:F4},{ratioError:F4},{Verdict(ratio - 1, ratioError, reliable)},{a.BulkEffectiveSampleSize:F0},{b.BulkEffectiveSampleSize:F0},{Findings(reference.Fit)},{Findings(other.Fit)},{reference.Sampling:F1},{other.Sampling:F1},{other.Searches},{other.Failures}"));
        }

        if (other.Hidden.Length == 0)
        {
            continue;
        }

        // Each gap is in posterior standard deviations of the reference.
        var gaps = reference.Hidden.Zip(other.Hidden, (a, b) =>
        {
            var sd = Stats.StandardDeviation<double>(a);
            return new[]
            {
                (Stats.Mean<double>(b) - Stats.Mean<double>(a)) / sd, (Quantile(b, 0.05) - Quantile(a, 0.05)) / sd,
                (Quantile(b, 0.95) - Quantile(a, 0.95)) / sd,
            };
        }).ToArray();
        for (var i = 0; i < 3; i++)
        {
            var label = i switch { 0 => "mean", 1 => "5%", _ => "95%" };
            double[] sizes = [.. gaps.Select(gap => Math.Abs(gap[i]))];
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{name},{dataset},{draws},{form},hidden {label},{gaps.Average(gap => gap[i]):F4},{Quantile(sizes, 0.5):F4},{sizes.Max():F4}"));
        }
    }
}

// Times five seeds at the default settings of the sampler. The forms take turns. Runs that do not count come first, until
// those of each form have taken two seconds, so that the compiler has optimized the code.
void Times(string name, Form[] forms, ulong[] seeds, double target)
{
    var item = Case.Create(name, root);
    forms = forms.Length == 0 ? item.Forms : forms;
    Array.ForEach(forms, form => item.Build(form)); // Stops at once if the case lacks one of them.
    foreach (var form in forms)
    {
        for (var spent = 0.0; spent < 2;)
        {
            spent += Run(item, form, new NutsOptions(10) { Warmup = 100, Draws = 100, TargetAcceptance = target }).Sampling;
        }
    }

    foreach (var seed in seeds.Length == 0 ? [11, 12, 13, 14, 15] : seeds)
    {
        foreach (var form in forms)
        {
            var run = Run(item, form, new NutsOptions(seed) { TargetAcceptance = target });
            var summaries = item.Settings.Select(setting => (Setting: setting, Summary: run.Fit[setting].Summary())).ToArray();
            var (weakest, summary) = summaries.MinBy(pair => pair.Summary.BulkEffectiveSampleSize);
            var steps = Enumerable.Range(0, 4).Average(chain => run.Fit.Statistics(chain).ToArray().Average(draw => draw.LeapfrogSteps));
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{name},{form},{target},{run.Fit.Seed},{run.Sampling:F3},{run.Drawing:F3},{weakest},{summary.BulkEffectiveSampleSize:F0},{summaries.Min(pair => pair.Summary.TailEffectiveSampleSize):F0},{summary.BulkEffectiveSampleSize / (run.Sampling + run.Drawing):F2},{steps:F1},{run.Fit.Divergences},{Findings(run.Fit)},{run.Searches},{run.Failures}"));
        }
    }
}

static (Posterior Fit, double[][] Hidden, double Sampling, double Drawing, long Searches, long Failures) Run(Case item, Form form,
    NutsOptions options)
{
    var fitted = item.Build(form);
    GC.Collect();
    var start = Stopwatch.GetTimestamp();
    var fit = fitted.Model.Sample(options);
    var sampling = Stopwatch.GetElapsedTime(start).TotalSeconds;
    var (searches, failures) = (fitted.Term?.Searches ?? 0, fitted.Term?.Failures ?? 0);
    start = Stopwatch.GetTimestamp();
    var hidden = form != Form.Exact ? fitted.Hidden(fit, options.Seed + 500) : [];
    return (fit, hidden, sampling, fitted.Term is null ? 0 : Stopwatch.GetElapsedTime(start).TotalSeconds, searches, failures);
}

static string Findings(Posterior fit)
{
    var findings = fit.CheckSampling().Findings;
    return findings.Count == 0 ? "passed" : string.Join(" + ", findings.CountBy(finding => finding.Diagnostic).Select(pair => $"{pair.Key} {pair.Value}"));
}

// Whether a gap is within a tenth, if its simulation error of two standard errors and the reference leave no doubt.
static string Verdict(double gap, double error, bool reliable) =>
    !reliable || Math.Abs(Math.Abs(gap) - 0.1) <= 2 * error ? "inconclusive" : Math.Abs(gap) < 0.1 ? "met" : "missed";

static double Quantile(double[] values, double probability)
{
    double[] sorted = [.. values.Order()];
    var position = probability * (sorted.Length - 1);
    var below = (int)position;
    return below + 1 == sorted.Length ? sorted[below] : double.Lerp(sorted[below], sorted[below + 1], position - below);
}

static string Here([CallerFilePath] string path = "") => path;
