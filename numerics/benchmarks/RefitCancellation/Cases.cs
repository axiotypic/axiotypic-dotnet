// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

internal sealed record Batch(string Name, Func<int, CancellationToken, object> Run, params string[] Stops)
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    // Include each public record, its controls and preliminary fit. Copy span properties before serialization.
    internal static byte[] Snapshot(object result)
    {
        static object Copy(PairsBootstrapReplicate r) => new { r.Status, Estimates = r.Estimates.ToArray() };
        object value = result is PairsBootstrap p
            ? new
            {
                p.Seed,
                p.Refits,
                p.Streams,
                p.Labels,
                p.Intervals,
                p.Failed,
                p.FailedJackknife,
                Samples = p.Replicates.Select(Copy),
                Deleted = p.Jackknife.Select(Copy),
            }
            : result;
        return JsonSerializer.SerializeToUtf8Bytes(value, s_options);
    }

    internal static IEnumerable<Batch> All()
    {
        var (x, y, group) = Data(10_000);
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
        var spec = new RegressionSpec(design, Response.Poisson(y), Link.Log);
        var small = GeneralizedLinearModel.FitPoisson(spec.Without(design.Schema.Term("x"))).GetFitOrThrow();
        var full = GeneralizedLinearModel.FitPoisson(spec).GetFitOrThrow();
        yield return new("fixed", (w, t) => ParametricBootstrapTest.CompareRecorded(
            small, full, 4, 14, RefitPolicy.LibraryDefaults, maxDegreeOfParallelism: w, cancellationToken: t),
            "between", "factor", "countSolve");

        var model = Poisson(Series.Create(y, name: "y")).On(Intercept + Continuous(Series.Create(x, name: "x"))
            + Varying(Intercept, Series.Create(group, name: "group"), levels: [.. group.Distinct()]));
        var reduced = GeneralizedLinearMixedModel.Fit(model.Without(model.Design.Schema.Term("x"))).GetFitOrThrow();
        var mixed = GeneralizedLinearMixedModel.Fit(model).GetFitOrThrow();
        yield return new("mixed", (w, t) => ParametricBootstrapTest.CompareMixedRecorded(
            reduced, mixed, 4, 14, RefitPolicy.LibraryDefaults, maxDegreeOfParallelism: w, cancellationToken: t),
            "between", "mixedSolve");

        var pairs = Fit(10_000);
        var options = new CountFitOptions { MaxIterations = 75 };
        yield return new("pairs", (w, t) => PairsBootstrap.ConfidenceIntervalsRecorded(
            pairs, 16, 55, RefitPolicy.Explicit, options, maxDegreeOfParallelism: w, cancellationToken: t),
            "beforeFit", "factor");
        var deleted = Fit(100);
        yield return new("delete", (w, t) => PairsBootstrap.ConfidenceIntervalsRecorded(
            deleted, 16, 55, RefitPolicy.Explicit, options, method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated,
            maxDegreeOfParallelism: w, cancellationToken: t), "beforeFit", "factor");

        var (column, counts, _) = Data(65_536);
        var large = new DesignMatrixBuilder().Intercept().Continuous("x", column).Build();
        var gaussian = new RegressionSpec(large, Response.Gaussian(Array.ConvertAll(counts, i => (double)i)), Link.Identity);
        var poisson = new RegressionSpec(large, Response.Poisson(counts), Link.Log);
        foreach (var target in new[] { gaussian, poisson })
        {
            var fit = GeneralizedLinearModel.Fit(target.Without(large.Schema.Term("x"))).GetFitOrThrow();
            yield return new(target == gaussian ? "gaussian" : "score", (w, t) => RegressionPermutationTest.Compare(
                fit, target, 8, 17, maxDegreeOfParallelism: w, cancellationToken: t),
                "beforeEvaluation", target == gaussian ? "gaussianSolve" : "countScore");
        }
    }

    internal static IEnumerable<Batch> Shuffles()
    {
        foreach (var (name, n, width) in new[] { ("single", 65_536, 65_536), ("blocks", 65_536, 256),
            ("pairs", 65_536, 2), ("exact", 6, 2) })
        {
            var (column, counts, _) = Data(n);
            var design = new DesignMatrixBuilder().Intercept().Continuous("x", column).Build();
            var spec = new RegressionSpec(design, Response.Gaussian(Array.ConvertAll(counts, i => (double)i)), Link.Identity);
            var fit = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x"))).GetFitOrThrow();
            var blocks = Enumerable.Range(0, n).Select(i => i / width).ToArray();
            yield return new(name, (w, t) => RegressionPermutationTest.Compare(fit, spec, 8, 17, blocks,
                maxDegreeOfParallelism: w, cancellationToken: t));
        }
    }

    private static PoissonFit Fit(int n)
    {
        var (x, y, _) = Data(n);
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
        return GeneralizedLinearModel.FitPoisson(new RegressionSpec(design, Response.Poisson(y), Link.Log)).GetFitOrThrow();
    }

    internal static (double[], int[], string[]) Data(int n)
    {
        var x = new double[n];
        var y = new int[n];
        var group = new string[n];
        for (var i = 0; i < n; i++)
        {
            var g = i / 5;
            x[i] = (i % 5 - 2) / 4d;
            y[i] = (int)Math.Round(4 * Math.Exp(0.4 * x[i] + 0.9 * Math.Sin(1.7 * g) + 0.3 * Math.Cos(3.5 * i)));
            group[i] = $"g{g}";
        }

        return (x, y, group);
    }
}
