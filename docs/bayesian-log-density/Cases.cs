// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;
using DiagnosisTrial;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace LogDensityStudy;

/// <summary>What is known about a case before the fit.</summary>
internal enum Group
{
    /// <summary>The sampler explores the posterior well. The model can still be wrong for its data.</summary>
    Sound,

    /// <summary>A model of the diagnosis trial whose posterior or settings are known to cause sampling trouble.</summary>
    Hard,

    /// <summary>A model written for this study, in which the log density should show trouble best. Its exact answers are known.</summary>
    Built,

    /// <summary>A built model that names the sum of squares, so the present check covers it. It enters no count of the rule.</summary>
    Named,
}

/// <summary>The exact distribution that every value of a built model shares.</summary>
internal sealed record Marginal(double Sd, Func<double, double> Above)
{
    /// <summary>The value that the given share of the distribution exceeds.</summary>
    internal double Exceeded(double share)
    {
        double low = 0, high = 1000;
        for (var i = 0; i < 100; i++)
        {
            var middle = (low + high) / 2;
            (low, high) = Above(middle) > share ? (middle, high) : (low, middle);
        }

        return high;
    }
}

/// <summary>One way to fit one model.</summary>
internal sealed record StudyCase(Group Group, string Case, Variant Variant, Marginal? Exact = null);

/// <summary>The models of the study.</summary>
internal static class Cases
{
    private const int Many = 50;

    // These sample badly. The other faults of the trial give a model that is wrong for its data but easy to sample, so a warning about the
    // sampler would be a false alarm there.
    private static readonly string[] s_hard = ["centered-weak", "noncentered-strong", "off-center", "unidentified", "separation", "two-modes",
        "heavy-tail", "too-short", "weak-rates", "many-rows", "twin-predictors", "sign-flip", "two-faults", "exponentials-close", "two-values",
        "row-effects", "two-answers"];

    // The trial found that these fixes do not make the posterior easy to sample.
    private static readonly string[] s_stillHard = ["sign-flip", "exponentials-close"];

    internal static readonly StudyCase[] All =
    [
        // The planet needs starts that only the library's internals can set.
        .. from c in (Case[])[.. Case.All, .. Unseen.All, .. Published.All]
           where c.Name != "planet"
           from v in c.Variants
           where v.Name is "original" or "fix"
           let hard = s_hard.Contains(c.Name) && (v.Name == "original" || s_stillHard.Contains(c.Name))
           select new StudyCase(hard ? Group.Hard : Group.Sound, c.Name, v),

        // The larger models and the single chain gave the possible false alarms in issue 2136.
        Plain(Group.Sound, "many-normals", "original", _ => Independent(200, new Normal(0, 1))),
        Plain(Group.Sound, "many-student-t", "original", _ => Independent(Many, new StudentT(4, 0, 1))),
        Plain(Group.Sound, "many-groups", "original", ManyGroups),
        new(Group.Sound, "healthy", Case.All.Single(c => c.Name == "healthy").Variants[0] with { Name = "one-chain", Options = o => o with { Chains = 1 } }),

        .. new[] { 1.25, 1.5, 1.75, 2 }.Select(wide => Plain(Group.Built, "two-widths", Label(wide), _ => TwoWidths(wide), Mixed(wide))),
        Plain(Group.Sound, "two-widths", "one-width", _ => TwoWidths(1), Mixed(1)),
        Plain(Group.Named, "two-widths", "1.5-named", _ => TwoWidths(1.5, named: true), Mixed(1.5)),
        .. new[] { 3.0, 5, 10 }.Select(freedom => Plain(Group.Built, "shared-scale", Label(freedom), _ => SharedScale(freedom), Student(freedom))),
        Plain(Group.Sound, "shared-scale", "100", _ => SharedScale(100), Student(100)),
        new(Group.Built, "brief-warm-up", new("5-steps", _ => TwoWidths(1), o => o with { Warmup = 5 }, ""), Mixed(1)),
    ];

    private static StudyCase Plain(Group group, string name, string variant, Func<int, Model> build, Marginal? exact = null) =>
        new(group, name, new(variant, build, o => o, ""), exact);

    private static string Label(double value) => FormattableString.Invariant($"{value}");

    private static Model Independent(int count, RealDistribution prior)
    {
        var m = new Model();
        m.Parameter("x", prior, new Dimension("item", count));
        return m;
    }

    private static Model ManyGroups(int seed)
    {
        var r = new Philox((ulong)(11_000_000 + seed));
        double[] y = [.. Enumerable.Range(0, Many).Select(_ => 2 + (3 * NormalDistribution.Standard.Sample(r)) + (3 * NormalDistribution.Standard.Sample(r)))];
        var m = new Model();
        var z = m.Parameter("z", new Normal(0, 1), new Dimension("group", Many));
        m.Observe("y", new Normal(m.Parameter("mu", new Normal(0, 5)) + (m.Parameter("tau", new HalfNormal(5)) * z), 3), y);
        return m;
    }

    // Many values that share one scale, which is not a parameter. This is a multivariate Student t density. A chain that is slow to change
    // the scale moves the log density slowly, and each value hides that behind its own noise.
    private static Model SharedScale(double degreesOfFreedom)
    {
        var m = new Model();
        var x = m.Parameter("x", new Normal(0, 1), new Dimension("item", Many));
        var squares = Sum(x * x);
        m.AddLogDensity((0.5 * squares) - (0.5 * (degreesOfFreedom + Many) * Log(1 + (squares / degreesOfFreedom))));
        return m;
    }

    // Two peaks with one center and different widths. All chains agree about every mean.
    private static Model TwoWidths(double wide, bool named = false)
    {
        var m = new Model();
        var x = m.Parameter("x", new Normal(0, 1), new Dimension("item", Many));
        var squares = Sum(x * x);
        m.AddLogDensity((0.5 * squares) + LogAddExp(-0.5 * squares, (-0.5 / (wide * wide) * squares) - (Many * Math.Log(wide))));
        if (named)
        {
            m.Deterministic("squares", squares);
        }

        return m;
    }

    private static Marginal Mixed(double wide)
    {
        var normal = NormalDistribution.Standard;
        return new(Math.Sqrt((1 + (wide * wide)) / 2), v => (normal.UpperProbability(v) + normal.UpperProbability(v / wide)) / 2);
    }

    private static Marginal Student(double degreesOfFreedom)
    {
        var t = new StudentTDistribution(degreesOfFreedom);
        return new(t.StandardDeviation, t.UpperProbability);
    }
}
