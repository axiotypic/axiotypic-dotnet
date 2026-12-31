// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.TuningReuse;

/// <summary>A way to run the refits. <c>Reuses</c> takes the tuning of the fit to all rows, and <c>Near</c> its last draws.</summary>
internal sealed record Method(string Name, int Warmup, bool Reuses, bool Near)
{
    // The two runs of the current method differ only in their seeds, so they show what chance alone does.
    internal static readonly Method[] All =
    [
        new("current", 500, false, false),
        new("current-again", 500, false, false),
        new("reuse", 50, true, false),
        new("reuse-near", 50, true, true),
        new("short", 100, false, false),
    ];

    internal NutsOptions Options(ulong seed, Tuning tuning)
    {
        var options = new NutsOptions(seed) { Warmup = Warmup, MaxDegreeOfParallelism = 1 };
        return Reuses ? options with { AdaptMass = false, InitialStepSize = tuning.StepSize } : options;
    }
}

/// <summary>The refits of one data set by one method, added up over the folds. One line of the results.</summary>
internal sealed record Row(string Problem, int Dataset, string Method, ulong FirstSeed, int Fits, int Passed,
    long WarmupGradients, long DrawGradients, double LowestBulk, double Elpd, string Failed)
{
    internal static string Header => string.Join(',', "problem", "dataset", "method", "first_seed", "fits", "passed",
        "warmup_gradients", "draw_gradients", "mean_lowest_bulk_ess", "elpd", "failed");

    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{Problem},{Dataset},{Method},{FirstSeed},{Fits},{Passed},{WarmupGradients},{DrawGradients},{LowestBulk:F1},{Elpd:F5},{Failed}");

    internal static Row Parse(string line)
    {
        var part = line.Split(',');
        return new(part[0], Whole(part[1]), part[2], ulong.Parse(part[3], CultureInfo.InvariantCulture), Whole(part[4]),
            Whole(part[5]), long.Parse(part[6], CultureInfo.InvariantCulture), long.Parse(part[7], CultureInfo.InvariantCulture),
            double.Parse(part[8], CultureInfo.InvariantCulture), double.Parse(part[9], CultureInfo.InvariantCulture), part[10]);

        static int Whole(string text) => int.Parse(text, CultureInfo.InvariantCulture);
    }
}

internal static class Study
{
    // Seeds never repeat: 100 for each data set, of which each method takes 10 and the fit to all rows takes number 99.
    private static ulong FirstSeed(int problem, int dataset) => (1_000_000_000UL * (ulong)(problem + 1)) + (100UL * (ulong)dataset);

    internal static Problem Generate(string name, int dataset) =>
        Problem.Generate(name, new Philox(FirstSeed(Array.IndexOf(Problem.Names, name), dataset), 1));

    internal const int MainDatasets = 100;

    // The rule needs these methods. The others ran on half of the data sets.
    internal static readonly string[] MainMethods = ["current", "current-again", "reuse"];

    internal static string[] MethodsFor(int dataset) =>
        dataset <= MainDatasets / 2 ? [.. Method.All.Select(method => method.Name)] : MainMethods;

    /// <summary>Fits one data set, then refits it without each fold by each method.</summary>
    internal static List<Row> Run(string name, int dataset, IReadOnlyCollection<string> methods)
    {
        var problem = Generate(name, dataset);
        var seeds = FirstSeed(Array.IndexOf(Problem.Names, name), dataset);
        var full = Fit.Run(problem.Full.Compile(), new NutsOptions(seeds + 99) { MaxDegreeOfParallelism = 1 });
        var chains = full.Sample.Chains;
        var tuning = Tuning.Average(chains);
        var last = chains.Select(chain => chain.Position(full.Sample.Options.Draws - 1).ToArray()).ToArray();
        List<Row> rows = [new(name, dataset, "all-rows", seeds + 99, 1, full.Check.Passed ? 1 : 0, full.WarmupGradients,
            full.DrawGradients, full.LowestBulk(), 0, full.Problems)];
        var folds = Enumerable.Range(0, Problem.FoldCount).Select(problem.LeaveOut).ToArray();
        for (var m = 0; m < Method.All.Length; m++)
        {
            var method = Method.All[m];
            if (!methods.Contains(method.Name))
            {
                continue;
            }

            var first = seeds + (ulong)(m * Problem.FoldCount);
            var row = new Row(name, dataset, method.Name, first, folds.Length, 0, 0, 0, 0, 0, "");
            for (var fold = 0; fold < folds.Length; fold++)
            {
                var (model, units) = folds[fold];
                var fit = Fit.Run(model.Training, method.Options(first + (ulong)fold, tuning), method.Reuses ? tuning : null,
                    method.Near ? last : null);
                // Score a fit that failed its checks too. The totals then cover the same rows for every method.
                row = row with
                {
                    Passed = row.Passed + (fit.Check.Passed ? 1 : 0),
                    WarmupGradients = row.WarmupGradients + fit.WarmupGradients,
                    DrawGradients = row.DrawGradients + fit.DrawGradients,
                    LowestBulk = row.LowestBulk + (fit.LowestBulk() / folds.Length),
                    Elpd = row.Elpd + model.Score(fit.Posterior, units, default).Sum(),
                    Failed = fit.Check.Passed ? row.Failed : $"{row.Failed} {fold}{fit.Problems}".TrimStart(),
                };
            }

            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Compares this program with the library. Both must give the same draws, checks and scores.</summary>
    internal static bool AgreesWithLibrary(string name)
    {
        var problem = Generate(name, 0);
        var options = new NutsOptions(5) { Draws = 200, Warmup = 200, MaxDegreeOfParallelism = 1 };
        var model = problem.Full.Compile();
        var ours = Fit.Run(model, options);
        var theirs = Sampling.NutsSampler.Sample(model, options);
        var same = ours.Sample.Chains.Zip(theirs.Chains).All(pair =>
            pair.First.Values.SequenceEqual(pair.Second.Values) && pair.First.StepSize == pair.Second.StepSize);
        var report = problem.Full.CrossValidate("y", problem.Folds, options, rebuild: problem.Rebuild, workers: 4,
            checks: new SamplingCheckOptions(100, 0, 0, int.MaxValue, int.MaxValue));
        foreach (var attempt in report.Attempts)
        {
            var (fold, units) = problem.LeaveOut(attempt.Fold);
            var scores = fold.Score(Fit.Run(fold.Training, attempt.Options).Posterior, units, default);
            same &= scores.SequenceEqual(attempt.Units.Select(unit => unit.Elpd ?? double.NaN));
        }

        return same;
    }
}
