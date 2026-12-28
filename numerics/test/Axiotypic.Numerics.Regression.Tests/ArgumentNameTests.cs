// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Numerics.Regression;

public sealed class ArgumentNameTests
{
    private static readonly RegressionSpec s_spec = Spec(1);
    private static readonly DesignSchema s_schema = s_spec.Design.Schema;
    private static readonly GaussianFit s_fixed = GeneralizedLinearModel.FitGaussian(s_spec).GetFitOrThrow();
    private static readonly MixedModelFit s_mixed = GeneralizedLinearMixedModel.Fit(
        s_spec.WithVarying(GroupIndex.Create(Series.Create([1, 1, 1, 2, 2, 2, 3, 3, 3], name: "g"), [1, 2, 3]),
            new DesignMatrixBuilder(9).Intercept().Build()),
        MixedModelMethod.RestrictedMaximumLikelihood).GetFitOrThrow();

    private static readonly LinearHypothesis s_zero = Contrast.Linear(s_schema, [0, 0], "zero").EqualTo();
    private static readonly LinearHypothesis s_other = Contrast.ForColumn(Spec(2).Design.Schema.Columns[1]).EqualTo();
    private static readonly LinearHypothesis s_repeated =
        Contrast.Stack(Contrast.ForColumn(s_schema.Columns[1]), Contrast.ForColumn(s_schema.Columns[1])).EqualTo();

    private static readonly Dictionary<string, (string Parameter, Action Call)> s_calls = new()
    {
        ["fixed estimate, other schema"] = ("contrast", () => s_fixed.Estimate(s_other.Contrast)),
        ["fixed t test, other schema"] = ("hypothesis", () => s_fixed.TTest(s_other)),
        ["fixed Wald test, other schema"] = ("hypothesis", () => s_fixed.WaldTest(s_other)),
        ["mixed estimate, other schema"] = ("contrast", () => s_mixed.Estimate(s_other.Contrast)),
        ["mixed estimate, zero contrast"] = ("row", () => _ = s_mixed.Estimate(s_zero.Contrast)[0]),
        ["mixed t test, other schema"] = ("hypothesis", () => s_mixed.TTest(s_other)),
        ["mixed t test, zero contrast"] = ("hypothesis", () => s_mixed.TTest(s_zero)),
        ["mixed Wald test, other schema"] = ("hypothesis", () => s_mixed.WaldTest(s_other)),
        ["mixed Wald test, zero contrast"] = ("hypothesis", () => s_mixed.WaldTest(s_zero)),
        ["mixed Wald test, dependent rows"] = ("hypothesis", () => s_mixed.WaldTest(s_repeated)),
        ["adjusted t test, zero contrast"] = ("hypothesis", () => s_mixed.KenwardRoger.TTest(s_zero)),
        ["adjusted Wald test, other schema"] = ("hypothesis", () => s_mixed.KenwardRoger.WaldTest(s_other)),
        ["adjusted Wald test, dependent rows"] = ("hypothesis", () => s_mixed.KenwardRoger.WaldTest(s_repeated)),
        ["pairs bootstrap, no workers"] = ("maxDegreeOfParallelism",
            () => PairsBootstrap.ConfidenceIntervals(s_fixed, 10, 1, maxDegreeOfParallelism: 0)),
        ["parametric bootstrap, no workers"] = ("maxDegreeOfParallelism",
            () => ParametricBootstrapTest.Compare(s_fixed, s_fixed, 10, 1, maxDegreeOfParallelism: 0)),
        ["mixed bootstrap, fewer than -1 workers"] = ("maxDegreeOfParallelism",
            () => ParametricBootstrapTest.Compare(s_mixed, s_mixed, 10, 1, maxDegreeOfParallelism: -2)),
        ["permutation test, fewer than -1 workers"] = ("maxDegreeOfParallelism",
            () => RegressionPermutationTest.Compare(s_fixed, s_spec, 10, 1, maxDegreeOfParallelism: -2)),
    };

    public static TheoryData<string> Calls => [.. s_calls.Keys];

    [Theory]
    [MemberData(nameof(Calls))]
    public void ErrorsNameTheParameterOfTheCaller(string name)
    {
        var (parameter, call) = s_calls[name];
        Assert.Equal(parameter, Assert.ThrowsAny<ArgumentException>(call).ParamName);
    }

    private static RegressionSpec Spec(double scale) => new(
        new DesignMatrixBuilder().Intercept().Continuous("x", new[] { scale, 2, 3, 1, 2, 4, 1, 3, 5 }).Build(),
        Response.Gaussian([1.2, 2.1, 2.9, 3.1, 4.3, 6.2, 0.1, 1.8, 4.4]), Link.Identity);
}
