// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace DiagnosisTrial;

/// <summary>Builds a case again with data that its fitted model made.</summary>
internal static class Twin
{
    [ThreadStatic]
    private static double[]? s_data;

    internal static double[] Or(double[] y) => s_data ?? y;

    internal static int[] Or(int[] y) => s_data is null ? y : [.. s_data.Select(v => (int)v)];

    internal static Model Build(Func<int, Model> build, int seed, double[] data)
    {
        s_data = data;
        try
        {
            return build(seed);
        }
        finally
        {
            s_data = null;
        }
    }
}

/// <summary>Two checks that the article suggested, and a comparison of its explanation for the golf example with the book's.</summary>
internal static class Checks
{
    internal const string ChainsHeader = "case,seed,passed,rhat,settled,gap,rowRhat,name,twinPassed,twinRhat,twinDivergences";
    internal const string GolfHeader = "data,starts,seed,passed,rhat,divergences,depthHits,gap,sigmaAngle,sigmaDistance";

    // The names were set before the first run. A peak that is 20 lower in log density has about 2e-9 of the height.
    private const double LargeGap = 20;
    private const double RowsAgree = 1.05;

    private static readonly string[] s_cases = ["two-modes", "sign-flip", "two-answers", "planet", "golf-distance", "golf-angle", "exponentials-close",
        "two-values", "row-effects", "centered-weak", "off-center", "unidentified", "separation"];

    // Do the chains disagree about the data, or only about names and signs? Is the trouble still there without misfit?
    internal static string[] Chains(int first, int count) => Trial.Run(
        from c in (Case[])[.. Case.All, .. Unseen.All, .. Published.All, .. Published.Golf]
        where s_cases.Contains(c.Name)
        from seed in Enumerable.Range(first, count)
        select (Case: c, seed), j =>
        {
            var v = j.Case.Variants[0];
            var (model, fit) = Fit(v.Build(j.seed), v, j.seed);
            var rhat = Largest(fit);
            var settled = fit.Quantities.Any(q => Signals.Separate(q.Draws(), fit.Chains, fit.Draws));
            var gap = Gap(fit, out var best);
            var rows = model.LogLikelihood(fit, "y");
            var rowRhat = Enumerable.Range(0, rows.Units.Count).Max(i => RankRHat(Row(rows, i), fit.Chains, fit.Draws));
            var name = rhat < 1.1 ? "none" : gap > LargeGap ? "stuck" : !settled ? "none" : rowRhat < RowsAgree ? "same predictions" : "two answers";

            // One dataset from the last draw of the chain with the highest density.
            var twin = "NaN,NaN,NaN";
            if (!fit.CheckSampling().Passed && j.Case.Name is not "two-modes" and not "sign-flip")
            {
                var made = model.Simulate(fit, (ulong)(3000 + j.seed))["y"];
                var data = Enumerable.Range(0, made.Length).Select(e => made.Draws(e)[(best + 1) * fit.Draws - 1]).ToArray();
                var (_, again) = Fit(Twin.Build(v.Build, j.seed, data), v, j.seed);
                twin = $"{(again.CheckSampling().Passed ? 1 : 0)},{F(Largest(again))},{again.Divergences}";
            }

            return $"{j.Case.Name},{j.seed},{(fit.CheckSampling().Passed ? 1 : 0)},{F(rhat)},{(settled ? 1 : 0)},{F(gap)},{F(rowRhat)},{name},{twin}";
        });

    // The article says that misfit slows the binomial golf model. The book says that the starting points do. Change one at a time.
    internal static string[] Golf(int first, int count) => Trial.Run(
        from data in (string[])["published", "simulated"]
        from starts in (string[])["default", "prior", "near"]
        from seed in Enumerable.Range(first, count)
        select (data, starts, seed), j =>
        {
            var putts = Putts.Published ?? throw new InvalidOperationException("The golf experiment needs a copy of golf_data_new.txt.");
            var options = new NutsOptions((ulong)(1000 + j.seed)) { MaxDegreeOfParallelism = 1 };
            if (j.data == "simulated")
            {
                // The middle of a fit that starts near the answer gives the values that make data without misfit.
                var (angle, distance) = Middle(Sample(putts, "near", options));
                putts = putts.Again(j.seed, angle, distance);
            }

            var fit = Sample(putts, j.starts, options);
            var middle = Middle(fit);
            return $"{j.data},{j.starts},{j.seed},{(fit.CheckSampling().Passed ? 1 : 0)},{F(Largest(fit))},{fit.Divergences},{fit.MaximumDepthHits},"
                + $"{F(Gap(fit, out _))},{F(middle.Angle)},{F(middle.Distance)}";
        });

    private static Posterior Sample(Putts putts, string starts, NutsOptions options)
    {
        var model = Published.Distance(putts, false);
        var compiled = model.Compile();
        return NutsSampler.Sample(compiled, options, starts switch
        {
            "prior" => Starts.FromPrior(model, compiled, options),
            "near" => Starts.NearGolf(compiled, options),
            _ => null,
        }).ToPosterior();
    }

    private static (double Angle, double Distance) Middle(Posterior fit) => (Median(fit["sigmaAngle"].Draws()), Median(fit["sigmaDistance"].Draws()));

    private static double Median(double[] v) => v.Order().ElementAt(v.Length / 2);

    private static (Model Model, Posterior Fit) Fit(Model model, Variant v, int seed)
    {
        var options = v.Options(new NutsOptions((ulong)(1000 + seed)) { MaxDegreeOfParallelism = 1 });
        var compiled = model.Compile();
        return (model, NutsSampler.Sample(compiled, options, v.Starts?.Invoke(model, compiled, options)).ToPosterior());
    }

    private static double Gap(Posterior fit, out int best)
    {
        var means = Enumerable.Range(0, fit.Chains).Select(c => fit.Statistics(c).ToArray().Average(d => d.LogDensity)).ToArray();
        best = Array.IndexOf(means, means.Max());
        return means.Max() - means.Min();
    }

    private static double[] Row(PointwiseLogLikelihood values, int row)
    {
        var span = values.AsTensorSpan();
        var one = new double[values.Source.Chains * values.Source.Draws];
        for (var i = 0; i < one.Length; i++)
        {
            one[i] = span[i / values.Source.Draws, i % values.Source.Draws, row];
        }

        return one;
    }

    private static double Largest(Posterior fit) => fit.Quantities.Max(q => RankRHat(q.Draws(), fit.Chains, fit.Draws));

    private static double RankRHat(double[] v, int chains, int draws) =>
        ChainDiagnostics.EvaluateRanks(new ReadOnlyTensorSpan<double>(v, [chains, draws])).RankNormalizedRHat;

    private static string F(double v) => v.ToString("G4", CultureInfo.InvariantCulture);
}
