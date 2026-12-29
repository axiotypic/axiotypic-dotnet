// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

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

    // An escape sequence, a line break and a mark that reverses the text, before more letters than a message shows.
    private static readonly string s_longName = "\u001b[31m\n\u202e" + new string('x', 100);

    private static readonly Dictionary<string, Action> s_namedCalls = new()
    {
        ["repeated column"] = () => GeneralizedLinearModel.FitGaussian(Named([1, 2, 3, 4], [1, 2, 3, 4])).GetFitOrThrow(),
        ["contrast that is not estimable"] = () =>
        {
            var spec = Named([1, 2, 3, 4], [1, 2, 3, 4]);
            var fit = GeneralizedLinearModel.FitEstimable(spec).GetFitOrThrow();
            fit.Estimate(Contrast.ForColumn(spec.Design.Schema.Columns[1]));
        },
        ["prediction rows that differ"] = () =>
        {
            double[] x = [1, 2, 3, 1, 2, 4, 1, 3, 5];
            var groups = GroupIndex.Create(Series.Create([1, 1, 1, 2, 2, 2, 3, 3, 3], name: "g"), [1, 2, 3]);
            var design = new DesignMatrixBuilder().Intercept().Continuous(s_longName, x).Build();
            var local = new DesignMatrixBuilder().Continuous(s_longName, x).Build();
            var fit = GeneralizedLinearMixedModel.Fit(new RegressionSpec(design, s_spec.Response, Link.Identity)
                .WithVarying(groups, local), MixedModelMethod.RestrictedMaximumLikelihood).GetFitOrThrow();
            var changed = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([1.0, 2, 3, 1, 2, 4, 1, 3, 6], s_longName));
            var effects = fit.Varying[0];
            fit.PredictMean(design, [effects.ForRows(effects.Schema.Transform(changed), groups)]);
        },
        ["robust error of a coefficient"] = () => FitOneRow().WithErrors(ErrorMethod.UnequalVariance(LeverageCorrection.HC0)).GetCoefficientTest(1),
        ["robust Wald test"] = () =>
        {
            var fit = FitOneRow();
            fit.WithErrors(ErrorMethod.UnequalVariance(LeverageCorrection.HC0)).WaldTest(Contrast.ForColumn(fit.Schema.Columns[1]).EqualTo());
        },
        ["bootstrap interval that rounding changes"] = () =>
        {
            // The two terms of the estimate are about 4e8 and cancel.
            var t = Enumerable.Range(0, 40).Select(i => 1e9 + i % 2).ToArray();
            var counts = t.Select((_, i) => 1_000_000_000 + i % 2 * 500_000_000 + i % 3).ToArray();
            var fit = GeneralizedLinearModel.FitPoisson(new RegressionSpec(
                new DesignMatrixBuilder().Intercept().Continuous("t", t).Build(), Response.Poisson(counts), Link.Log)).GetFitOrThrow();
            PairsBootstrap.ConfidenceIntervals(fit, 2, 1, Contrast.Linear(fit.Schema, [1, 1e9], s_longName));
        },
    };

    public static TheoryData<string> Calls => [.. s_calls.Keys];

    public static TheoryData<string> NamedCalls => [.. s_namedCalls.Keys];

    [Theory]
    [MemberData(nameof(Calls))]
    public void ErrorsNameTheParameterOfTheCaller(string name)
    {
        var (parameter, call) = s_calls[name];
        Assert.Equal(parameter, Assert.ThrowsAny<ArgumentException>(call).ParamName);
    }

    [Theory]
    [MemberData(nameof(NamedCalls))]
    public void AnErrorShowsPartOfALongNameWithNoControlCharacters(string name)
    {
        var message = Assert.ThrowsAny<Exception>(s_namedCalls[name]).Message;
        Assert.Contains(@"'\u001b[31m\u000a\u202exxx", message, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('x', 65), message, StringComparison.Ordinal);
        Assert.DoesNotContain(message, char.IsControl);
        Assert.DoesNotContain('\u202e', message);
    }

    private static RegressionSpec Named(double[] first, double[] second) => new(
        new DesignMatrixBuilder().Continuous("first", first).Continuous(s_longName, second).Build(),
        Response.Gaussian([1, 3, 2, 5]), Link.Identity);

    // Only the last row has a value in the second column, so its residual is zero.
    private static GaussianFit FitOneRow() =>
        GeneralizedLinearModel.FitGaussian(Named([1, 2, 3, 0], [0, 0, 0, 1])).GetFitOrThrow();

    private static RegressionSpec Spec(double scale) => new(
        new DesignMatrixBuilder().Intercept().Continuous("x", new[] { scale, 2, 3, 1, 2, 4, 1, 3, 5 }).Build(),
        Response.Gaussian([1.2, 2.1, 2.9, 3.1, 4.3, 6.2, 0.1, 1.8, 4.4]), Link.Identity);
}
