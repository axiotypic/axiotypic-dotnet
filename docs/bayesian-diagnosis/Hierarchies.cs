// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace DiagnosisTrial;

/// <summary>The same hierarchical model in two sets of coordinates.</summary>
internal static class Hierarchies
{
    internal const string FormsHeader = "groups,rowsPerGroup,seed,form," + Signals.Header + ",scaleMean,scaleError";
    internal const string LibraryHeader = "rowsPerGroup,seed,form,passed,findings,stepsPerDraw";

    private static readonly int[] s_groups = [8, 30];
    private static readonly double[] s_rowsPerGroup = [0.25, 0.5, 1, 2, 4, 8, 16, 64, 256];
    private static readonly bool[] s_centered = [false, true];
    private static readonly int[] s_libraryRows = [1, 4, 16, 64];
    private static readonly string[] s_forms = ["GroupEffects", "GroupEffects four times longer", "centered"];

    // The spread between groups is 1 and each row has variance 1, so n rows give a group mean with variance 1 / n.
    internal static string[] Forms(int first, int count) => Trial.Run(
        from groups in s_groups
        from rows in s_rowsPerGroup
        from seed in Enumerable.Range(first, count)
        from centered in s_centered
        select (groups, rows, seed, centered), j =>
        {
            var r = new Philox((ulong)(9_000_000 + 1000 * j.seed + j.groups));
            var y = new double[j.groups];
            for (var i = 0; i < y.Length; i++)
            {
                y[i] = NormalDistribution.Standard.Sample(r) + NormalDistribution.Standard.Sample(r) / Math.Sqrt(j.rows);
            }

            var m = new Model();
            var mu = m.Parameter("mu", new Normal(0, 2));
            var tau = m.Parameter("tau", new HalfNormal(2));
            var g = new Dimension("group", j.groups);
            var theta = j.centered ? m.Parameter("theta", new Normal(mu, tau), g)
                : m.Deterministic("theta", mu + tau * m.Parameter("z", new Normal(0, 1), g));
            m.Observe("y", new Normal(theta, 1 / Math.Sqrt(j.rows)), y);
            var options = new NutsOptions((ulong)j.seed) { MaxDegreeOfParallelism = 1 };
            var signals = Signals.Measure(m, options, "");
            var t = m.Sample(options)["tau"].Draws();
            var mean = t.Average();
            var ess = ChainDiagnostics.EvaluateRanks(new ReadOnlyTensorSpan<double>(t, [4, t.Length / 4])).BulkEffectiveSampleSize;
            var error = Math.Sqrt(t.Sum(v => (v - mean) * (v - mean)) / (t.Length - 1) / ess);
            return FormattableString.Invariant(
                $"{j.groups},{j.rows},{j.seed},{(j.centered ? "centered" : "noncentered")},{signals},{mean:G6},{error:G4}");
        });

    // A random intercept through GroupEffects, against the same model with the group means as parameters.
    internal static string[] Library(int first, int count) => Trial.Run(
        from rows in s_libraryRows
        from seed in Enumerable.Range(first, count)
        from form in s_forms
        where rows >= 16 || !form.EndsWith("longer", StringComparison.Ordinal)
        select (rows, seed, form), j =>
        {
            const int Groups = 30;
            var r = new Philox((ulong)(5_000_000 + 100 * j.seed + j.rows));
            var truth = Enumerable.Range(0, Groups).Select(_ => 2 + NormalDistribution.Standard.Sample(r)).ToArray();
            int[] id = [.. Enumerable.Range(0, Groups * j.rows).Select(i => i % Groups)];
            double[] y = [.. id.Select(g => truth[g] + NormalDistribution.Standard.Sample(r))];
            var m = new Model();
            if (j.form == "centered")
            {
                var mean = m.Parameter("mu", new Normal(0, 5));
                var tau = m.Parameter("tau", new HalfNormal(2));
                m.Observe("y", new Normal(m.Parameter("theta", new Normal(mean, tau), new Dimension("group", Groups))[id], 1), y);
            }
            else
            {
                string[] names = [.. Enumerable.Range(0, Groups).Select(i => FormattableString.Invariant($"g{i:D2}"))];
                var school = Series.Create(id.Select(i => names[i]).ToArray(), name: "school",
                    categories: new CategorySet<string>(names, ordered: false));
                var spec = Gaussian(Series.Create(y, name: "y")).On(Intercept + (Intercept | school));
                var beta = m.Coefficients("beta", spec.Design.Schema, new Normal(0, 5));
                var u = m.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(2)));
                m.Observe("y", spec, beta, varying: [u], standardDeviation: 1);
            }

            var longer = j.form.EndsWith("longer", StringComparison.Ordinal) ? 4 : 1;
            var fit = m.Sample(new NutsOptions((ulong)j.seed) { MaxDegreeOfParallelism = 1, Warmup = 500 * longer, Draws = 1000 * longer });
            var check = fit.CheckSampling();
            var steps = Enumerable.Range(0, 4).Average(c => fit.Statistics(c).ToArray().Average(d => (double)d.LeapfrogSteps));
            var findings = string.Join('+', check.Findings.Select(f => f.Diagnostic).Distinct().Order());
            return FormattableString.Invariant($"{j.rows},{j.seed},{j.form},{(check.Passed ? 1 : 0)},{findings},{steps:F1}");
        });
}
