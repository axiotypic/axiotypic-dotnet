// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using System.Runtime.CompilerServices;
using Axiotypic.Modeling;
using Axiotypic.Numerics;
using Axiotypic.Numerics.GaussianProcesses;

namespace Axiotypic.Bayesian;

/// <summary>Checks that a scope declares everything that a model can, under its own name.</summary>
public sealed class ModelScopeTests
{
    private static readonly NutsOptions s_settings = new(29) { Chains = 2, Warmup = 100, Draws = 50 };

    // The members of Model that a scope leaves out, each with its reason. A test fails if an entry is not needed.
    private static readonly Dictionary<string, string> s_left = new(StringComparer.Ordinal)
    {
        ["get_Root()"] = "A scope is already a place in the model.",
        ["Compile()"] = "It uses the whole model.",
        ["Sample(NutsOptions, IReadOnlyList<Double[]>, CancellationToken)"] = "It uses the whole model.",
        ["SamplePrior(Int32, UInt64, CancellationToken)"] = "It uses the whole model.",
        ["PredictExpected(ParameterDraws, CancellationToken)"] = "It uses the whole model.",
        ["PredictExpectedWithNewGroups(ParameterDraws, UInt64, CancellationToken)"] = "It uses the whole model.",
        ["PredictGaussianProcess(String, ParameterDraws, ReadOnlySpan<Double>, Expr, Nullable<UInt64>, CancellationToken)"] =
            "It uses the draws of the whole model.",
        ["PredictGaussianProcess`1(String, ParameterDraws, ReadOnlySpan<T>, Expr, Nullable<UInt64>, CancellationToken)"] =
            "It uses the draws of the whole model.",
        ["Simulate(ParameterDraws, UInt64, CancellationToken)"] = "It uses the whole model.",
        ["LogLikelihood(Posterior, String, CancellationToken)"] = "It uses the draws of the whole model.",
    };

    [Fact]
    public void AScopeHasEveryMemberThatBuildsAModel()
    {
        var scope = Members(typeof(ModelScope)).ToDictionary(m => m.Signature, m => m.Details, StringComparer.Ordinal);
        var model = Members(typeof(Model)).ToDictionary(m => m.Signature, m => m.Details, StringComparer.Ordinal);
        var missing = model.Keys.Except(scope.Keys, StringComparer.Ordinal).ToArray();
        var lacks = string.Join("; ", missing.Except(s_left.Keys, StringComparer.Ordinal));
        Assert.True(lacks.Length == 0, $"A scope lacks {lacks}");
        var unused = string.Join("; ", s_left.Keys.Except(missing, StringComparer.Ordinal));
        Assert.True(unused.Length == 0, $"The list has entries that it does not need: {unused}");

        // A call with named or omitted arguments must also mean the same on both.
        Assert.All(model.Where(m => scope.ContainsKey(m.Key)), m => Assert.Equal(m.Value, scope[m.Key]));
    }

    [Fact]
    public void OneComponentDeclaresItsOwnPredictionInEachScope()
    {
        var token = TestContext.Current.CancellationToken;
        static void Component(ModelScope scope, double[] observed)
        {
            var mean = scope.Parameter("mean", new Normal(0, 1));
            scope.Observe("y", new Normal(mean, 0.5), observed);
            scope.Outcome("next", new Normal(mean, 0.5), 2);
        }

        var model = new Model();
        Component(model.Scope("first"), [0.2, 0.4]);
        Component(model.Scope("second"), [-1.5, -1.1, -0.9]);
        var fit = model.Sample(s_settings, cancellationToken: token);
        var means = model.PredictExpected(fit, token);
        var simulated = model.Simulate(fit, 3, token);
        Assert.Equal(["first.y", "first.next", "second.y", "second.next"], simulated.Variables.Select(v => v.Name));
        foreach (var name in new[] { "first", "second" })
        {
            Assert.Equal(fit[$"{name}.mean"].Draws(), means[$"{name}.next"].Draws(1));
        }

        Assert.NotEqual(simulated["first.next"].Draws(), simulated["second.next"].Draws());
        Assert.Throws<ArgumentException>(() => model.Scope("first").Outcome("next", new Normal(0, 1), 1));
    }

    [Fact]
    public void AnErrorAboutANameShowsTheFullNameAndTheArgumentOfTheCaller()
    {
        var scope = new Model().Scope("a").Scope("b");
        var error = Assert.Throws<ArgumentException>("name", () => scope.Outcome("x.y", new Normal(0, 1), 1));
        Assert.Contains("'a.b.x.y'", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<ArgumentException>("name", () => scope.FreeParameter("x\ny"));
        Assert.Contains("'a.b.x?y'", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("name", () => scope.GaussianProcess(" ", [0d], 1, 1));
        Assert.Throws<ArgumentException>("segment", () => scope.Scope("x.y"));
    }

    [Fact]
    public void APredictionInAScopeDoesNotChangeTheDensity()
    {
        var model = new Model();
        var scope = model.Scope("part");
        var mean = scope.Parameter("mean", new Normal(0, 1));
        scope.Observe("y", new Normal(mean, 0.5), [0.2, 0.4]);
        double[] point = [0.3];
        var before = new double[1];
        var after = new double[1];
        var density = model.Compile().Evaluate(point, before);
        scope.Outcome("next", new Normal(mean, 0.5), 2);
        Assert.Equal(density, model.Compile().Evaluate(point, after));
        Assert.Equal(before, after);
    }

    // Every argument differs from its default, so that a scope cannot drop or swap one without a different result.
    [Fact]
    public void EachNewMemberDoesWhatTheModelDoes()
    {
        var token = TestContext.Current.CancellationToken;
        var direct = new Model();
        Declare(direct, "part.");
        var scoped = new Model();
        Declare(scoped.Scope("part"));

        var expected = direct.Compile();
        var actual = scoped.Compile();
        Assert.Equal(expected.Parameters.Select(p => (p.Name, p.Length, p.Transform, p.Dimension?.Name)),
            actual.Parameters.Select(p => (p.Name, p.Length, p.Transform, p.Dimension?.Name)));
        var random = new Philox(3, 0);
        double[] point = [.. Enumerable.Range(0, actual.CoordinateCount).Select(_ => random.NextDouble() - 0.5)];
        var gradient = new double[point.Length];
        var expectedGradient = new double[point.Length];
        var density = actual.Evaluate(point, gradient);
        Assert.True(double.IsFinite(density));
        Assert.Equal(expected.Evaluate(point, expectedGradient), density);
        Assert.Equal(expectedGradient, gradient);

        var settings = new NutsOptions(7) { Chains = 1, Warmup = 20, Draws = 10 };
        var fit = expected.Sample(settings, cancellationToken: token);
        var again = actual.Sample(settings, cancellationToken: token);
        foreach (var (left, right) in new[]
        {
            (expected.PredictExpected(fit, token), actual.PredictExpected(again, token)),
            (expected.Simulate(fit, 5, token), actual.Simulate(again, 5, token)),
        })
        {
            Assert.Equal(left.Variables.Select(v => v.Name), right.Variables.Select(v => v.Name));
            Assert.All(right.Variables, v => Assert.StartsWith("part.", v.Name, StringComparison.Ordinal));
            foreach (var variable in left.Variables)
            {
                for (var i = 0; i < variable.Length; i++)
                {
                    Assert.Equal(variable.Draws(i), right[variable.Name].Draws(i));
                }
            }
        }

        Assert.Equal(direct.PredictGaussianProcess("part.marginal", fit, [0.5], 0.25, 9, token)["observed"].Draws(),
            scoped.PredictGaussianProcess("part.marginal", again, [0.5], 0.25, 9, token)["observed"].Draws());
    }

    private static readonly GroupIndex<string> s_groups =
        GroupIndex.Create(Series.Create(["a", "b", "a"], name: "school"), ["a", "b"]);
    private static readonly DesignMatrix s_design =
        new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build();
    private static readonly RegressionSpec s_gaussian =
        new(s_design, Response.Gaussian([1d, 2, 4]), Link.Identity, Offset.Fixed([0.5, 0, 1]));
    private static readonly RegressionSpec s_mixed =
        new RegressionSpec(s_design, Response.Binomial([1, 2, 3], 5), Link.Logit)
            .WithVarying(s_groups, s_design, Covariance.Diagonal);
    private static readonly GaussianGroupPrior s_spreads =
        GaussianGroupPrior.Diagonal(new HalfNormal(1), new HalfNormal(0.5));

    private static void Declare(Model at, string p)
    {
        var free = at.FreeParameter(p + "free");
        var several = at.FreeParameter(p + "several", new Dimension("site", 2));
        at.AddLogDensity((-0.5 * free * free) - Functions.Sum(several * several));
        var beta = at.Coefficients(p + "beta", s_design.Schema, new Normal(0, 1));
        at.Outcome(p + "values", new HalfNormal(Functions.Exp(free)), 2);
        at.Outcome(p + "clumped", new BetaBinomial(Functions.Exp(free), 2), [7, 9]);
        at.Outcome(p + "counts", new Binomial(Functions.Logistic(free)), [7, 9]);
        at.Outcome(p + "events", new Poisson(Functions.Exp(free)), 3);
        at.Outcome(p + "rows", s_gaussian, s_design, beta, Offset.Fixed([3d, 2, 1]), standardDeviation: 0.7,
            additionalPredictor: free);
        var u = at.GroupEffects(p + "u", s_mixed.Varying[0], s_spreads);
        at.Outcome(p + "mixed", s_mixed, s_design, beta, varying: [u], trials: [4, 5, 6]);
        var curve = at.GaussianProcess(p + "curve", [0, 1, 1.5], 0.8, 1.2, GaussianProcessKernel.Matern32, 1e-3);
        var whole = at.GaussianProcess<int>(p + "whole", [0, 1, 3], 0.8, 1.2, GaussianProcessKernel.Matern32, 1e-3);
        at.AddLogDensity(Functions.Sum(curve.Values * whole.Values));
        at.ObserveGaussianProcess(p + "marginal", [0, 1, 1.5], [0.1, 0.2, -0.4], 0.8, 1.2, 0.3, free,
            GaussianProcessKernel.Matern52, 1e-3);
        at.ObserveGaussianProcess<int, float>(p + "single", [0, 1], [0.25f, 0.5f], 0.8, 1.2, 0.3, free,
            GaussianProcessKernel.Matern52, 1e-3);
    }

    private static void Declare(ModelScope at)
    {
        var free = at.FreeParameter("free");
        var several = at.FreeParameter("several", new Dimension("site", 2));
        at.AddLogDensity((-0.5 * free * free) - Functions.Sum(several * several));
        var beta = at.Coefficients("beta", s_design.Schema, new Normal(0, 1));
        at.Outcome("values", new HalfNormal(Functions.Exp(free)), 2);
        at.Outcome("clumped", new BetaBinomial(Functions.Exp(free), 2), [7, 9]);
        at.Outcome("counts", new Binomial(Functions.Logistic(free)), [7, 9]);
        at.Outcome("events", new Poisson(Functions.Exp(free)), 3);
        at.Outcome("rows", s_gaussian, s_design, beta, Offset.Fixed([3d, 2, 1]), standardDeviation: 0.7,
            additionalPredictor: free);
        var u = at.GroupEffects("u", s_mixed.Varying[0], s_spreads);
        at.Outcome("mixed", s_mixed, s_design, beta, varying: [u], trials: [4, 5, 6]);
        var curve = at.GaussianProcess("curve", [0, 1, 1.5], 0.8, 1.2, GaussianProcessKernel.Matern32, 1e-3);
        var whole = at.GaussianProcess<int>("whole", [0, 1, 3], 0.8, 1.2, GaussianProcessKernel.Matern32, 1e-3);
        at.AddLogDensity(Functions.Sum(curve.Values * whole.Values));
        at.ObserveGaussianProcess("marginal", [0, 1, 1.5], [0.1, 0.2, -0.4], 0.8, 1.2, 0.3, free,
            GaussianProcessKernel.Matern52, 1e-3);
        at.ObserveGaussianProcess<int, float>("single", [0, 1], [0.25f, 0.5f], 0.8, 1.2, 0.3, free,
            GaussianProcessKernel.Matern52, 1e-3);
    }

    // The public methods, properties and fields of the type and its base types, and the extension methods for them. It does
    // not see extension properties, or an extension method whose first type is a generic parameter.
    private static IEnumerable<(string Signature, string Details)> Members(Type type)
    {
        const BindingFlags Any =
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;
        var extensions = type.Assembly.GetExportedTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(m => m.IsDefined(typeof(ExtensionAttribute), false)
                && m.GetParameters()[0].ParameterType.IsAssignableFrom(type));
        return type.GetMethods(Any).Where(m => m.GetBaseDefinition().DeclaringType != typeof(object))
            .Select(m => Describe(m, 0)).Concat(extensions.Select(m => Describe(m, 1)))
            .Concat(type.GetFields(Any).Select(f => (f.Name, Name(f.FieldType))));
    }

    private static (string Signature, string Details) Describe(MethodInfo method, int skip)
    {
        var parameters = method.GetParameters().Skip(skip).ToArray();
        var name = method.Name + (method.IsGenericMethod ? $"`{method.GetGenericArguments().Length}" : "");
        var types = parameters.Select(p => Name(p.ParameterType));
        var names = parameters.Select(p => p.Name + (p.HasDefaultValue ? $" = {p.DefaultValue}" : ""));
        return ($"{name}({string.Join(", ", types)})", $"{Name(method.ReturnType)} {name}({string.Join(", ", names)})");
    }

    // The type arguments tell apart two overloads that take spans of different elements.
    private static string Name(Type type) => type.IsGenericType
        ? $"{type.Name.Split('`')[0]}<{string.Join(", ", type.GetGenericArguments().Select(Name))}>"
        : type.Name;
}
