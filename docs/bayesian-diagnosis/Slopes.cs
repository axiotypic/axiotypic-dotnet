// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace DiagnosisTrial;

/// <summary>A regression whose slopes share an estimated scale, in both forms of the slopes.</summary>
internal static class Slopes
{
    internal const string RepairsHeader = "data,slopes,rows,seed,findings,divergences,again,target095,target099";
    internal const string Header = "data,slopes,rows,seed,form,passed,findings,dataShare,ess,stepsPerDraw,scaleMean,scaleError";

    private static readonly string[] s_data = ["independent", "correlated", "yes or no"];
    private static readonly int[] s_slopes = [5, 12, 50];
    private static readonly int[] s_rows = [4, 16, 64, 256, 1024];

    // Tests on slopes the limits that came from group effects. The plan in issue 2351 came before the first run.
    internal static string[] Rule(int first, int count) => Trial.Run(
        from data in s_data
        from slopes in s_slopes
        from rows in s_rows
        from seed in Enumerable.Range(first, count)
        from form in Enum.GetValues<ParameterCoordinates>()
        select (data, slopes, rows, seed, form), j =>
        {
            var fit = Declare(j.data, j.slopes, j.rows, j.seed, j.form).Sample(Options(j.seed, j.form));
            var check = fit.CheckSampling();

            // The prior centers the slopes on zero, so the share compares their variances with the squared scale.
            var left = Enumerable.Range(1, j.slopes).Average(i => Math.Pow(fit["beta"].Summary(i).StandardDeviation, 2));
            var between = fit["tau"].Draws().ToArray().Average(t => t * t);
            var scale = fit["tau"].Summary();
            var ess = fit.Summary().Min(s => s.EffectiveSampleSize);
            var steps = Enumerable.Range(0, 4).Average(c => fit.Statistics(c).ToArray().Average(d => (double)d.LeapfrogSteps));
            return FormattableString.Invariant($"{j.data},{j.slopes},{j.rows},{j.seed},{j.form},{(check.Passed ? 1 : 0)},{Findings(check)},")
                + FormattableString.Invariant($"{1 - (left / between):G3},{ess:F0},{steps:F1},{scale.Mean:G6},{scale.MonteCarloStandardError:G4}");
        });

    // Fits each failure of the standardized form again. Another random seed is the control, because some failures would pass
    // a second time anyway.
    internal static string[] Repairs(int first, int count) => [.. Trial.Run(
        from data in s_data
        from slopes in s_slopes
        from rows in s_rows
        from seed in Enumerable.Range(first, count)
        select (data, slopes, rows, seed), j =>
        {
            var model = Declare(j.data, j.slopes, j.rows, j.seed, ParameterCoordinates.Standardized);
            var options = Options(j.seed, ParameterCoordinates.Standardized);
            var check = model.Sample(options).CheckSampling();
            if (check.Passed)
            {
                return "";
            }

            var other = options with { Seed = options.Seed + 1_000_000 };
            var passed = new[] { other, other with { TargetAcceptance = 0.95 }, other with { TargetAcceptance = 0.99 } }
                .Select(o => model.Sample(o).CheckSampling().Passed ? 1 : 0);
            var divergences = check.Findings.Where(f => f.Diagnostic == SamplingDiagnostic.Divergences).Sum(f => f.Value);
            return FormattableString.Invariant($"{j.data},{j.slopes},{j.rows},{j.seed},{Findings(check)},{divergences},{string.Join(',', passed)}");
        }).Where(line => line.Length > 0)];

    private static string Findings(SamplingCheck check) => string.Join('+', check.Findings.Select(f => f.Diagnostic).Distinct().Order());

    // The two forms share a dataset and not the sampler's random numbers.
    private static NutsOptions Options(int seed, ParameterCoordinates form) =>
        new((ulong)(seed + (form == ParameterCoordinates.Values ? 500_000 : 0))) { MaxDegreeOfParallelism = 1 };

    internal static Model Declare(string data, int slopes, int rows, int seed, ParameterCoordinates form)
    {
        var r = new Philox(((ulong)(10 + Array.IndexOf(s_data, data)) << 48) + (ulong)(30_000_000 + (1_000_000 * slopes) + (1000L * rows) + seed));
        double Next() => NormalDistribution.Standard.Sample(r);

        // The signal has the same size for any number of slopes. Two correlated predictors have a correlation of 0.8.
        double[] truth = [.. Enumerable.Range(0, slopes).Select(_ => Next() / Math.Sqrt(slopes))];
        var x = new double[slopes][];
        double[] common = [.. Enumerable.Range(0, rows).Select(_ => data == "correlated" ? Next() : 0)];
        var own = data == "correlated" ? Math.Sqrt(0.2) : 1;
        var design = new DesignMatrixBuilder().Intercept();
        var mean = new double[rows];
        for (var k = 0; k < x.Length; k++)
        {
            x[k] = [.. common.Select(c => (Math.Sqrt(0.8) * c) + (own * Next()))];
            design = design.Continuous<double>(FormattableString.Invariant($"x{k + 1}"), x[k]);
            mean = [.. mean.Zip(x[k], (m, value) => m + (truth[k] * value))];
        }

        var matrix = design.Build();
        var model = new Model();
        var tau = model.Parameter("tau", new HalfNormal(1));
        var scales = Functions.Concat([5, .. Enumerable.Repeat(tau, slopes)]);
        var beta = model.Coefficients("beta", matrix.Schema, new Normal(0, scales), form);
        if (data == "yes or no")
        {
            int[] answers = [.. mean.Select(m => r.NextDouble() < 1 / (1 + Math.Exp(-m)) ? 1 : 0)];
            int[] trials = [.. answers.Select(_ => 1)];
            model.Observe("y", new RegressionSpec(matrix, Response.Binomial(answers, trials), Link.Logit), beta);
        }
        else
        {
            double[] y = [.. mean.Select(m => m + Next())];
            model.Observe("y", new RegressionSpec(matrix, Response.Gaussian(y), Link.Identity), beta, standardDeviation: 1);
        }

        return model;
    }
}
