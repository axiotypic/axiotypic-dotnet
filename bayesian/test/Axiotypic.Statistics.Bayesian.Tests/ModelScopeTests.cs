// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using Axiotypic.Statistics.GaussianProcesses;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ModelScopeTests
{
    [Fact]
    public void EveryModelDeclarationHasTheSameSignatureInAScope()
    {
        const BindingFlags declared = BindingFlags.Instance | BindingFlags.DeclaredOnly | BindingFlags.Public;
        // Root starts the first scope. Compilation, inference and evaluation use the whole model.
        var declarations = typeof(Model).GetMethods(declared).Where(method => method.Name is not (
            "get_Root" or nameof(Model.Compile) or nameof(Model.Sample) or nameof(Model.SampleWithRepairs) or nameof(Model.SamplePrior)
            or nameof(Model.FindBestFit) or nameof(Model.FitMaximumLikelihood)
            or nameof(Model.CheckDerivatives) or nameof(Model.CompareChains)
            or nameof(Model.CheckPredictions) or nameof(Model.CheckStatistics) or nameof(Model.CheckSuppliedStatistics)
            or nameof(Model.CheckSurvival) or nameof(Model.LogLikelihood) or nameof(Model.LogPrior) or nameof(Model.Sensitivity)
            or nameof(Model.RefitFlagged) or nameof(Model.LeaveOut) or nameof(Model.CrossValidate)
            or nameof(Model.ValidateForecasts) or nameof(Model.ValidateForecastsAt)
            or nameof(Model.PredictExpectedResponse) or nameof(Model.Simulate) or nameof(Model.Calculate)
            or nameof(Model.PredictExpectedResponseWithNewGroups) or nameof(Model.PredictGaussianProcess)));
        var scoped = typeof(ModelScope).GetMethods(declared);
        Assert.Equal(declarations.Select(Signature).Order(StringComparer.Ordinal),
            scoped.Select(Signature).Order(StringComparer.Ordinal));

        // MethodInfo includes the return type, generic arguments and parameter types. Also check named arguments.
        static string Signature(MethodInfo method) =>
            $"{method} ({string.Join(", ", method.GetParameters().Select(p => p.Name))})";
    }

    [Fact]
    public void EachComponentPredictsWithItsOwnParametersWithoutChangingTheDensity()
    {
        var model = Build(true);
        var before = new double[2];
        var after = new double[2];
        Assert.Equal(Build(false).Compile().Evaluate([0.25, -0.5], before),
            model.Compile().Evaluate([0.25, -0.5], after));
        Assert.Equal(before, after);

        var token = TestContext.Current.CancellationToken;
        var draws = model.SamplePrior(8, 17, token);
        var means = model.PredictExpectedResponse(draws, token);
        foreach (var prefix in new[] { "left", "right" })
        {
            for (var i = 0; i < draws.Draws; i++)
            {
                var mu = draws.GetDraw(0, i)[prefix + ".mu"];
                var expected = means.GetDraw(0, i);
                Assert.Equal(mu, expected[prefix + ".next"]);
                Assert.Equal(5 / (1 + Math.Exp(-mu)), expected[prefix + ".hits", 0], 1e-12);
                Assert.Equal(0d, expected[prefix + ".hits", 1]);
                Assert.Equal(Math.Exp(mu), expected[prefix + ".events"], 1e-12);
            }
        }

        static Model Build(bool predict)
        {
            var model = new Model();
            Declare(model.Scope("left"));
            Declare(model.Scope("right"));
            return model;

            void Declare(ModelScope scope)
            {
                var mu = scope.Parameter("mu", new Normal(0, 1));
                scope.Observe("y", new Normal(mu, 1), [1d]);
                if (predict)
                {
                    scope.Outcome("next", new Normal(mu, 1), 1);
                    int[] trials = [5, 0];
                    scope.Outcome("hits", new Binomial(Functions.Logistic(mu)), trials);
                    trials[0] = 20;
                    scope.Outcome("events", new Poisson(Functions.Exp(mu)), 1);
                }
            }
        }
    }

    [Fact]
    public void RegressionOutcomesUseTheNewOffsetAndPreserveTheNameRegistry()
    {
        var design = new DesignMatrixBuilder(1).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1d]), Link.Identity, Offset.Fixed([4d]));
        var model = new Model();
        var scope = model.Scope("station").Scope("first");
        var beta = scope.Coefficients("beta", design.Schema, new Normal(0, 1));
        var rows = design.Schema.Transform(1);
        scope.Outcome("next", spec, rows, beta, Offset.Fixed([2d]), standardDeviation: 1, additionalPredictor: 0.5);
        Assert.Throws<ArgumentException>(() => model.Outcome("station.first.next", new Normal(0, 1), 1));
        Assert.Throws<ArgumentException>("name", () => scope.Outcome("bad.name", new Normal(0, 1), 1));
        Assert.Throws<ArgumentException>("name", () => scope.FreeParameter(" "));
        Assert.Throws<ArgumentException>("segment", () => scope.Scope("bad.name"));
        var token = TestContext.Current.CancellationToken;
        var prior = model.SamplePrior(1, 15, token);
        var means = model.PredictExpectedResponse(prior, token);
        Assert.Equal(prior.GetDraw(0, 0)["station.first.beta"] + 2.5, means.GetDraw(0, 0)["station.first.next"], 1e-12);
    }

    [Fact]
    public void ScopedCurvesKeepNumericConversionsAndTheirQualifiedNames()
    {
        int[] days = [0, 1, 1];
        float[] values = [0.5f, 1, 2];
        var model = new Model();
        var scope = model.Scope("site");
        var scale = scope.FreeParameter("logScale");
        scope.AddLogDensity(-0.5 * scale * scale);
        var length = Functions.Exp(scale);
        var curve = scope.GaussianProcess("curve", days, length, 1, GaussianProcessKernel.Matern32);
        scope.ObserveGaussianProcess("joint", days, values, length, 1, 0.5, mean: curve.Values, jitter: 1e-9);

        var direct = new Model();
        var logScale = direct.FreeParameter("site.logScale");
        direct.AddLogDensity(-0.5 * logScale * logScale);
        var directLength = Functions.Exp(logScale);
        var reference = direct.GaussianProcess("site.curve", [0d, 1, 1], directLength, 1,
            GaussianProcessKernel.Matern32);
        direct.ObserveGaussianProcess("site.joint", [0d, 1, 1], [0.5, 1, 2], directLength, 1, 0.5,
            mean: reference.Values, jitter: 1e-9);

        var graph = model.Compile();
        Assert.Equal("site.logScale", graph.Parameters[0].Name);
        Assert.Equal("site.curve.z", graph.Parameters[1].Name);
        Assert.Throws<ArgumentException>(() => model.Parameter("site.joint", new Normal(0, 1)));
        var expected = new double[3];
        var actual = new double[3];
        Assert.Equal(direct.Compile().Evaluate([0.25, 1, -1], expected), graph.Evaluate([0.25, 1, -1], actual));
        Assert.Equal(expected, actual);
    }
}
