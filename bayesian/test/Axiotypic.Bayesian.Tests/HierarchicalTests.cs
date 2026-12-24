// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;
using static Axiotypic.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Bayesian;

public sealed class HierarchicalTests
{
    private static readonly double[] Age = [-1, -1, 0, 1, 1, 0];
    private static readonly double[] Study = [-1, 1, 1, 1, -1, -1];
    private static readonly int[] Successes = [3, 4, 5, 7, 8, 5];

    private static RegressionSpec Schools(bool correlated, bool multiple = false)
    {
        var age = Series.Create(Age.ToArray(), name: "age10");
        var school = Series.Create(["B", "A", "C", "B", "C", "A"], name: "school",
            categories: new CategorySet<string>(["C", "B", "A"]));
        var line = Intercept + age;
        if (multiple)
        {
            line += Series.Create(Study.ToArray(), name: "study");
        }

        var counts = Binomial(Series.Create(Successes.ToArray(), name: "y"), 10);
        return counts.On(line + (correlated ? (line | school) : Varying(line, school, Covariance.Diagonal)));
    }

    private static CompiledModel BuildSchool(bool correlated, bool multiple = false)
    {
        var spec = Schools(correlated, multiple);
        var scales = spec.Design.Schema.Columns.Select(c => new HalfNormal(c.Index == 0 ? 1 : 0.5)).ToArray();
        var prior = correlated ? GaussianGroupPrior.Correlated(scales, CorrelationPrior.Lkj(2))
            : GaussianGroupPrior.Diagonal(scales);
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var u = model.GroupEffects("school", spec.Varying[0], prior);
        model.Observe("y", spec, beta, varying: [u]);
        model.Deterministic("eta", Functions.Dot(spec.Design, beta) + u.Contribution);
        model.Deterministic("p", spec.PredictMean(beta, varying: [u]));
        return model.Compile();
    }

    private static Dictionary<string, double[]> At(CompiledModel model, double[] position)
    {
        var variables = model.Outputs.Select(o =>
            new PosteriorVariable(1, 1, o.Name, o.Expression.Length, o.Dimension, null, true)).ToArray();
        model.EvaluateOutputs(position, new double[model.OutputWorkspaceLength], variables, 0, 0, 0);
        return variables.ToDictionary(v => v.Name, v => Enumerable.Range(0, v.Length).Select(i => v.Draws(i)[0]).ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SixRowsMatchIndependentScalarDensityAndEveryGradient(bool correlated)
    {
        var model = BuildSchool(correlated);
        double[] q = correlated
            ? [0.25, 0.5, Math.Log(0.5), Math.Log(0.25), Math.Log(4), 1, -1, 0, -1, 0, 1]
            : [0.25, 0.5, Math.Log(0.5), 1, -1, 0, Math.Log(0.25), -1, 0, 1];
        double[] expected = correlated ? [-0.6, 0.3, 0.25, 0.1, 0.95, 0.75] : [-0.75, 0.5, 0.25, 0.25, 1, 0.75];
        Assert.Equal(q.Length, model.CoordinateCount);
        var gradient = new double[q.Length];
        var value = model.Evaluate(q, gradient);
        Assert.Equal(Reference(q, correlated), value, 11);
        var outputs = At(model, q);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], outputs["eta"][i], 12);
            Assert.Equal(1 / (1 + Math.Exp(-expected[i])), outputs["p"][i], 12);
        }

        for (var k = 0; k < q.Length; k++)
        {
            var original = q[k];
            q[k] = original + 1e-5;
            var above = Reference(q, correlated);
            q[k] = original - 1e-5;
            var below = Reference(q, correlated);
            q[k] = original;
            Assert.InRange(Math.Abs(gradient[k] - ((above - below) / 2e-5)), 0, 1e-7);
        }

        if (correlated)
        {
            Assert.Equal(-1.186602975, gradient[4], 9);
            q[4] = 0;
            Assert.Equal([-0.75, 0.5, 0.25, 0.25, 1, 0.75], At(model, q)["eta"]);
        }
    }

    // Direct, normalized scalar density. For two coefficients, (1 + rho)/2 ~ Beta(2, 2).
    private static double Reference(double[] q, bool correlated)
    {
        static double NormalLog(double x) => -0.5 * (x * x + Math.Log(2 * Math.PI));
        var a = Math.Exp(q[2]);
        var b = Math.Exp(q[correlated ? 3 : 6]);
        var target = NormalLog(q[0]) + NormalLog(q[1]) + NormalLog(a) + NormalLog(2 * b) + Math.Log(8 * a * b);
        var p = correlated ? 1 / (1 + Math.Exp(-q[4])) : 0.5;
        var rho = 2 * p - 1;
        if (correlated)
        {
            target += Math.Log(6 * p * p * (1 - p) * (1 - p));
        }

        ReadOnlySpan<int> codes = [1, 0, 2, 1, 2, 0];
        ReadOnlySpan<int> ways = [120, 210, 252, 120, 45, 252];
        for (var j = 0; j < 3; j++)
        {
            target += NormalLog(q[(correlated ? 5 : 3) + j]) + NormalLog(q[^(3 - j)]);
        }

        for (var i = 0; i < codes.Length; i++)
        {
            var z1 = q[(correlated ? 5 : 3) + codes[i]];
            var z2 = q[^(3 - codes[i])];
            var slope = b * (rho * z1 + Math.Sqrt(1 - rho * rho) * z2);
            var eta = q[0] + a * z1 + Age[i] * (q[1] + slope);
            target += Math.Log(ways[i]) + Successes[i] * eta - 10 * Math.Log(1 + Math.Exp(eta));
        }

        return target;
    }

    [Fact]
    public void MultipleSlopesMatchTheIndependentFSharpReference()
    {
        var model = BuildSchool(true, true);
        double[] q = [0.25, 0.5, -0.25, Math.Log(0.5), Math.Log(0.25), Math.Log(0.4), Math.Log(4), -Math.Log(9),
            Math.Log(4), 1, -1, 0, -1, 0, 1, 0.5, -1, 1];
        var gradient = new double[q.Length];
        Assert.Equal(-36.06529188216334, model.Evaluate(q, gradient), 11);
        var outputs = At(model, q);
        double[] expected = [-0.478, -0.318, 0.336, -0.022, 0.864, 1.368];
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], outputs["eta"][i], 12);
        }

        var correlations = outputs["school.correlation"];
        Assert.Equal(0.6, correlations[0], 12);
        Assert.Equal(-0.8, correlations[1], 12);
        Assert.Equal(-0.192, correlations[2], 12);
        CheckDerivatives(model, q);
        CheckDerivatives(model, new double[18]);
        CheckDerivatives(model, Enumerable.Range(0, 18).Select(i => 0.6 * Math.Cos(i)).ToArray());
    }

    [Fact]
    public void ScopedComponentAndFormulaHaveTheSameNamesDensityAndElevenDerivatives()
    {
        var formula = BuildSchool(true);
        var spec = Schools(true);
        var fixedPart = new RegressionSpec(spec.Design, spec.Response, spec.Link);
        var groups = spec.Varying[0].Groups;
        var age = Functions.DesignColumn(spec.Design, spec.Design.Schema.Columns[1]);

        Expr Line(ModelScope school)
        {
            var intercept = school.Scope("intercept");
            var slope = school.Scope("slope");
            var sa = intercept.Parameter("scale", new HalfNormal(1));
            var sb = slope.Parameter("scale", new HalfNormal(0.5));
            var factor = school.CorrelationMatrix("correlation", 2, CorrelationPrior.Lkj(2)).Cholesky;
            var dimension = Dimension.ForGroups(groups);
            var za = intercept.Parameter("z", new Normal(0, 1), dimension);
            var zb = slope.Parameter("z", new Normal(0, 1), dimension);
            var a = intercept.Deterministic("effect", sa * za);
            var b = slope.Deterministic("effect", sb * (factor[1, 0] * za + factor[1, 1] * zb));
            return Functions.ByRow(groups, a) + age * Functions.ByRow(groups, b);
        }

        Func<ModelScope, Expr> component = Line;
        var graph = new Model();
        var beta = graph.Root.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var delta = component(graph.Scope("school"));
        graph.Root.Observe("y", fixedPart, beta, additionalPredictor: delta);
        var manual = graph.Compile();
        Assert.Equal(formula.Parameters.Select(p => p.Name), manual.Parameters.Select(p => p.Name));
        var q = Enumerable.Range(0, 11).Select(i => Math.Sin(i)).ToArray();
        var left = new double[11];
        var right = new double[11];
        Assert.Equal(formula.Evaluate(q, left), manual.Evaluate(q, right), 12);
        for (var i = 0; i < q.Length; i++)
        {
            Assert.Equal(left[i], right[i], 12);
        }

        var error = Assert.Throws<ArgumentException>(() => graph.Parameter("school.slope.scale", new HalfNormal(1)));
        Assert.Contains("school.slope.scale", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => graph.Scope("school.slope"));
        Assert.Throws<ArgumentException>(() => graph.Scope("school").Parameter("bad\nname", new HalfNormal(1)));
        Assert.Throws<ArgumentException>(() => graph.Scope(" "));
    }

    private static void CheckDerivatives(CompiledModel model, double[] q)
    {
        var gradient = new double[q.Length];
        var scratch = new double[q.Length];
        Assert.True(double.IsFinite(model.Evaluate(q, gradient)));
        for (var i = 0; i < q.Length; i++)
        {
            var saved = q[i];
            q[i] = saved + 1e-5;
            var above = model.Evaluate(q, scratch);
            q[i] = saved - 1e-5;
            var below = model.Evaluate(q, scratch);
            q[i] = saved;
            Assert.InRange(Math.Abs(gradient[i] - ((above - below) / 2e-5)), 0, 1e-7);
        }
    }
}
