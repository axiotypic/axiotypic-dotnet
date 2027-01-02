// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace DiagnosisTrial;

/// <summary>The same hierarchical model in different coordinates.</summary>
internal static class Hierarchies
{
    internal const string FormsHeader = "groups,rowsPerGroup,seed,form," + Signals.Header + ",scaleMean,scaleError";
    internal const string RefitsHeader = "groups,rowsPerGroup,seed,form,twinPassed,twinRhat,twinDivergences";
    internal const string RepairsHeader = "groups,rowsPerGroup,seed,form,findings,divergences,again,target095,target099,longer,otherForm";
    internal const string LibraryHeader = "rowsPerGroup,seed,form,passed,findings,stepsPerDraw";

    internal const string RuleHeader = "data,groups,rowsPerGroup,seed,form,passed,findings,dataShare,ess,stepsPerDraw,scaleMean,scaleError";

    // The degrees of freedom of the Student t effects.
    private const double Freedom = 4;

    private static readonly int[] s_groups = [8, 30];
    private static readonly double[] s_rowsPerGroup = [0.25, 0.5, 1, 2, 4, 8, 16, 64, 256];
    private static readonly bool[] s_centered = [false, true];
    private static readonly int[] s_libraryRows = [1, 4, 16, 64];
    private static readonly string[] s_data = ["normal", "student", "successes", "unequal"];
    private static readonly int[] s_ruleGroups = [5, 12, 50];
    private static readonly int[] s_ruleRows = [1, 4, 16, 64, 256];
    private static readonly string[] s_forms = ["GroupEffects", "GroupEffects four times longer", "deviations", "group means", "group means around beta"];

    // The spread between groups is 1 and each row has variance 1, so n rows give a group mean with variance 1 / n.
    internal static string[] Forms(int first, int count) => Trial.Run(
        from groups in s_groups
        from rows in s_rowsPerGroup
        from seed in Enumerable.Range(first, count)
        from centered in s_centered
        select (groups, rows, seed, centered), j =>
        {
            var y = Data(j.groups, j.rows, j.seed);
            var m = Groups(y, j.rows, j.centered);
            var options = Options(j.seed, j.centered);
            var signals = Signals.Measure(m, options, "");
            var tau = m.Sample(options).Summary().Single(s => s.Name == "tau");
            return FormattableString.Invariant(
                $"{j.groups},{j.rows},{j.seed},{(j.centered ? "centered" : "noncentered")},{signals},{tau.Mean:G6},{tau.MonteCarloStandardError:G4}");
        });

    // The data come from the model, so no failure here comes from a misfit. Fits each failure again to data simulated from it.
    internal static string[] Refits(int first, int count) => Trial.Run(
        from groups in s_groups
        from rows in s_rowsPerGroup
        from seed in Enumerable.Range(first, count)
        from centered in s_centered
        select (groups, rows, seed, centered), j =>
        {
            var m = Groups(Data(j.groups, j.rows, j.seed), j.rows, j.centered);
            var options = Options(j.seed, j.centered);
            var fit = m.Sample(options);
            var twin = fit.CheckSampling().Passed ? "NaN,NaN,NaN"
                : Checks.Describe(Groups(Checks.Simulated(m, fit, j.seed), j.rows, j.centered).Sample(options));
            return FormattableString.Invariant($"{j.groups},{j.rows},{j.seed},{(j.centered ? "centered" : "noncentered")},{twin}");
        });

    // Tries four changes on each failure. Another random seed is the control, because some failures would pass a second time anyway.
    internal static string[] Repairs(int first, int count) => [.. Trial.Run(
        from groups in s_groups
        from rows in s_rowsPerGroup
        from seed in Enumerable.Range(first, count)
        from centered in s_centered
        select (groups, rows, seed, centered), j =>
        {
            var y = Data(j.groups, j.rows, j.seed);
            var m = Groups(y, j.rows, j.centered);
            var options = Options(j.seed, j.centered);
            var check = m.Sample(options).CheckSampling();
            if (check.Passed)
            {
                return "";
            }

            var other = options with { Seed = options.Seed + 1_000_000 };
            NutsOptions[] changes = [other, other with { TargetAcceptance = 0.95 }, other with { TargetAcceptance = 0.99 },
                other with { Warmup = 4 * other.Warmup, Draws = 4 * other.Draws }];
            var passed = changes.Select(o => m.Sample(o)).Append(Groups(y, j.rows, !j.centered).Sample(other)).Select(f => f.CheckSampling().Passed ? 1 : 0);
            var divergences = check.Findings.Where(f => f.Diagnostic == SamplingDiagnostic.Divergences).Sum(f => f.Value);
            return FormattableString.Invariant($"{j.groups},{j.rows},{j.seed},{(j.centered ? "centered" : "noncentered")},")
                + FormattableString.Invariant($"{string.Join('+', check.Findings.Select(f => f.Diagnostic).Distinct().Order())},{divergences},{string.Join(',', passed)}");
        }).Where(line => line.Length > 0)];

    // The two forms share a dataset and not the sampler's random numbers, so their Monte Carlo errors are independent.
    private static NutsOptions Options(int seed, bool centered) => new((ulong)(seed + (centered ? 500_000 : 0))) { MaxDegreeOfParallelism = 1 };

    private static double[] Data(int groups, double rows, int seed)
    {
        var r = new Philox((ulong)(9_000_000 + 1000 * seed + groups));
        var y = new double[groups];
        for (var i = 0; i < y.Length; i++)
        {
            y[i] = NormalDistribution.Standard.Sample(r) + NormalDistribution.Standard.Sample(r) / Math.Sqrt(rows);
        }

        return y;
    }

    private static Model Groups(double[] y, double rows, bool centered)
    {
        var m = new Model();
        var mu = m.Parameter("mu", new Normal(0, 2));
        var tau = m.Parameter("tau", new HalfNormal(2));
        var g = new Dimension("group", y.Length);
        var theta = centered ? m.Parameter("theta", new Normal(mu, tau), g)
            : m.Deterministic("theta", mu + tau * m.Parameter("z", new Normal(0, 1), g));
        m.Observe("y", new Normal(theta, 1 / Math.Sqrt(rows)), y);
        return m;
    }

    // Tests the limits on the data share with settings that did not shape them. A row says as much about its group as a
    // reading with standard deviation 2. The kind "unequal" has groups with each number of rows, so it has one setting.
    internal static string[] Rule(int first, int count) => Trial.Run(
        from data in s_data
        from groups in s_ruleGroups
        from rows in data == "unequal" ? [0] : s_ruleRows
        from seed in Enumerable.Range(first, count)
        from form in Enum.GetValues<ParameterCoordinates>()
        select (data, groups, rows, seed, form), j =>
        {
            var student = j.data == "student";
            var fit = Declare(j.data, j.groups, j.rows, j.seed, j.form).Sample(Options(j.seed, j.form == ParameterCoordinates.Values));
            var check = fit.CheckSampling();

            // As in Signals, with the variance of a Student t effect in place of its squared scale.
            double[][] draws = [.. Enumerable.Range(0, j.groups).Select(i => fit["theta"].Draws(i).ToArray())];
            double[] center = [.. Enumerable.Range(0, draws[0].Length).Select(k => draws.Average(d => d[k]))];
            var left = draws.Average(d =>
            {
                double[] effect = [.. d.Zip(center, (a, b) => a - b)];
                var mean = effect.Average();
                return effect.Average(e => (e - mean) * (e - mean));
            });
            var between = fit["tau"].Draws().ToArray().Average(t => t * t) * (student ? Freedom / (Freedom - 2) : 1);
            var scale = fit["tau"].Summary();
            var ess = fit.Summary().Min(s => s.EffectiveSampleSize);
            var steps = Enumerable.Range(0, 4).Average(c => fit.Statistics(c).ToArray().Average(d => (double)d.LeapfrogSteps));
            var findings = string.Join('+', check.Findings.Select(f => f.Diagnostic).Distinct().Order());
            return FormattableString.Invariant($"{j.data},{j.groups},{j.rows},{j.seed},{j.form},{(check.Passed ? 1 : 0)},{findings},")
                + FormattableString.Invariant($"{1 - (left / between):G3},{ess:F0},{steps:F1},{scale.Mean:G6},{scale.MonteCarloStandardError:G4}");
        });

    // A size of 0 gives the groups unequal numbers of rows.
    internal static Model Declare(string data, int count, int size, int seed, ParameterCoordinates form)
    {
        var r = new Philox(((ulong)Array.IndexOf(s_data, data) << 48) + (ulong)(20_000_000 + (100_000 * count) + (1000 * size) + seed));
        var student = data == "student";
        var effects = new StudentTDistribution(Freedom);
        int[] rows = [.. Enumerable.Range(0, count).Select(i => size > 0 ? size : s_ruleRows[i % s_ruleRows.Length])];
        double[] truth = [.. rows.Select(_ => 0.5 + (student ? effects.Sample(r) : NormalDistribution.Standard.Sample(r)))];
        var m = new Model();
        var mu = m.Parameter("mu", new Normal(0, 2));
        var tau = m.Parameter("tau", new HalfNormal(2));
        var theta = m.Parameter("theta", student ? new StudentT(Freedom, mu, tau) : new Normal(mu, tau), new Dimension("group", count), form);
        if (data == "successes")
        {
            int[] successes = [.. truth.Zip(rows, (t, n) => Enumerable.Range(0, n).Count(_ => r.NextDouble() < 1 / (1 + Math.Exp(-t))))];
            m.Observe("y", new Binomial(Functions.Logistic(theta)), Response.Binomial(successes, rows));
        }
        else
        {
            double[] errors = [.. rows.Select(n => 2 / Math.Sqrt(n))];
            m.Observe("y", new Normal(theta, Expr.Constant(errors)), [.. truth.Zip(errors, (t, e) => t + (e * NormalDistribution.Standard.Sample(r)))]);
        }

        return m;
    }

    // A random intercept through GroupEffects, against the same model with the deviations or the group means as parameters.
    // The last form keeps the intercept of the regression. Its effect is a sampled group mean minus that intercept.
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
            var groups = new Dimension("group", Groups);
            if (j.form is "deviations" or "group means")
            {
                var mean = m.Parameter("mu", new Normal(0, 5));
                var tau = m.Parameter("tau", new HalfNormal(2));
                m.Observe("y", new Normal(j.form == "deviations" ? mean + m.Parameter("u", new Normal(0, tau), groups)[id]
                    : m.Parameter("theta", new Normal(mean, tau), groups)[id], 1), y);
            }
            else if (j.form == "group means around beta")
            {
                var spec = Gaussian(Series.Create(y, name: "y")).On(Intercept);
                var beta = m.Coefficients("beta", spec.Design.Schema, new Normal(0, 5));
                var intercept = beta.Values[0];
                var tau = m.Parameter("tau", new HalfNormal(2));
                var effect = m.Deterministic("effect", m.Parameter("theta", new Normal(intercept, tau), groups) - intercept);
                m.Observe("y", spec, beta, standardDeviation: 1, additionalPredictor: effect[id]);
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
