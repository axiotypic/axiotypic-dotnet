// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal;
using Axiotypic.Causal.Modeling;
using Axiotypic.Causal.Regression;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

// A caller's own namespace, where neither library has priority.
namespace Consumer.WithBoth;

public sealed class NamespaceTests
{
    [Fact]
    public void BothNamespacesWorkInOneFileWithoutQualifiedNames()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var s = builder.AddObservedVariable("s");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(s, t);
        builder.AddArrow(s, y);
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        int[] treated = [0, 0, 1, 1, 0, 0, 1, 1];
        int[] strata = [0, 0, 0, 0, 1, 1, 1, 1];
        int[] outcome = [0, 1, 0, 1, 0, 1, 0, 1];
        int[] copies = [3, 1, 2, 2, 2, 2, 1, 4];
        int[] rows = [.. Enumerable.Range(0, 8).SelectMany(i => Enumerable.Repeat(i, copies[i]))];
        DataFrame people =
        [
            Series.Create([.. rows.Select(i => treated[i])], name: "t"),
            Series.Create([.. rows.Select(i => strata[i])], name: "s"),
            Series.Create([.. rows.Select(i => outcome[i])], name: "y"),
        ];
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<int>("t") + Formula.Continuous<int>("s"));
        var comparison = question.AdjustFor([s]).BindOutcome(recipe, people).RequirePlan()
            .Compare(treated: SeriesValue.FromInt32(1), control: SeriesValue.FromInt32(0));

        // GlmResult and FitGlm are the Causal names. Glm, GlmSpec and ExtendedGlmResult are the Statistics names.
        GlmResult effect = comparison.FitGlm();
        var expected = effect.Fit.GetFitOrThrow();
        var design = new DesignMatrixBuilder().Intercept().Continuous<int>("t", treated).Continuous<int>("s", strata).Build();
        ExtendedGlmResult result = Glm.Fit(GlmSpec.Create(design, Response.Bernoulli(outcome), MeanLink.Logit,
            VarianceLaw.Binomial, weights: ObservationWeights.Frequency(copies)));
        var fit = result.GetFitOrThrow();
        Assert.Equal(expected.ObservationCount, fit.ObservationCount);
        for (var j = 0; j < 3; j++)
        {
            Assert.Equal(expected.Coefficients[j], fit.Coefficients[j], 1e-9);
        }
    }
}
