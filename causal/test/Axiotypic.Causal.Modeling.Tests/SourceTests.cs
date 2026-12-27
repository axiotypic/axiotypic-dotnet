// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Causal.Modeling;

public sealed class SourceTests
{
    [Fact]
    public void AFormulaAndABuilderPreserveTheSourcesOfAnInteractionBesideALiteralColon()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var prior = builder.Observed("prior");
        var literal = builder.Observed("a:b");
        var outcome = builder.Observed("passed");
        var graph = builder.Arrow(t, outcome).Arrow(prior, outcome).Arrow(literal, outcome).Build();
        var question = graph.TotalEffect(t, outcome).AdjustFor(prior, literal);
        var aliases = VariableMap.Create().Map(t, "a").Map(prior, "b").Map(outcome, "exam");

        var a = Series.Create([0, 1, 0, 1], name: "a");
        var b = Series.Create(["B", "A", "C", "A"], name: "b");
        var column = Series.Create([2d, 4, 6, 8], name: "a:b");
        var exam = Series.Create([0, 1, 1, 1], name: "exam");
        DataFrame frame = [a, b, column, exam];
        string[] levels = ["A", "B", "C"];
        var coding = Coding.Treatment("B");
        var terms = Formula.Continuous<int>("a") * Formula.Categorical("b", coding, levels)
            + Formula.Continuous<double>("a:b", Center.Mean, Scale.By(2));
        var formula = Formula.Bernoulli("exam").On(Formula.Intercept + terms).Bind(frame);
        var design = new DesignMatrixBuilder().Intercept().Continuous(a).Categorical(b, coding, levels)
            .Interaction("a", "b").Continuous(column, Center.Mean, Scale.By(2)).Build();
        var built = new RegressionSpec(design, Response.Bernoulli(exam), Link.Logit);

        foreach (var spec in new[] { formula, built })
        {
            var result = question.CheckOutcome(spec, aliases);
            Assert.True(result.Report.Passed);
            Assert.True(graph.CheckMechanism(outcome, spec, names: aliases).Report.Passed);
            Assert.Equal([t, prior, literal], result.Inputs);
            Assert.Equal([prior, literal], result.Formula!.Variables);
            Assert.Equal([ModelCode.TreatmentInteraction, ModelCode.ConditionalOddsRatio], result.Report.Diagnostics.Select(d => d.Code));
            var interaction = result.Mapping.Where(s => s.Term?.Kind == TermKind.Interaction);
            Assert.Equal([t, prior], interaction.Select(s => s.Variable));
            var main = result.Mapping.Single(s => s.Name == "a:b");
            Assert.Same(literal, main.Variable);
            Assert.Equal(TermKind.Continuous, main.Term!.Kind);
            Assert.Equal(typeof(double), main.Input!.ItemType);
            var numeric = Assert.IsType<ContinuousInput<double>>(main.Input);
            Assert.Equal(5, numeric.Center);
            Assert.Equal(2, numeric.Divisor);
            Assert.Equal(("b", "B"), Assert.Single(result.Report.Diagnostics[0].ReferenceValues));
            Assert.Contains(("a:b", "5"), result.Report.Diagnostics[1].ReferenceValues);
        }
    }

    [Fact]
    public void AHiddenCommonCauseGivesBothTheWitnessAndTheFailureOfAdjustment()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var u = builder.Latent("u");
        var y = builder.Observed("y");
        var graph = builder.Arrow(u, t).Arrow(u, y).Arrow(t, y).Build();
        var question = graph.TotalEffect(t, y);
        var check = question.CheckOutcome(Spec("t"));
        Assert.Null(check.Formula);
        Assert.Contains(check.Report.Diagnostics, item => item.Code == ModelCode.NoAdjustmentSet);
        var path = check.Report.Diagnostics.Single(item => item.Code == ModelCode.OpenBackDoor).Adjustment!.Path;
        Assert.Equal([t, u, y], path);

        var spec = Spec("t", "u");
        foreach (var result in new[] { question.CheckOutcome(spec), graph.CheckMechanism(y, spec) })
        {
            Assert.Equal(ModelStatus.Fail, result.Report.Status);
            Assert.Same(u, Assert.Single(result.Report.Diagnostics.Single(d => d.Code == ModelCode.LatentInput).Variables));
        }
    }

    [Fact]
    public void AReversedChainRetainsTheNoPathAdvisoryAndItsValidAdjustment()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var d = builder.Observed("d");
        var y = builder.Observed("y");
        var question = builder.Arrow(y, d).Arrow(d, t).Build().TotalEffect(t, y);
        var check = question.CheckOutcome(Spec("t", "d"));
        Assert.Equal([d], check.Formula!.Variables);
        Assert.Equal(ModelCode.NoCausalPath, Assert.Single(check.Report.Diagnostics).Code);
        Assert.Contains(question.CheckOutcome(Spec("t")).Report.Diagnostics, item => item.Code == ModelCode.OpenBackDoor);
    }

    [Theory]
    [InlineData(false, ModelCode.TreatmentDescendant, ModelStatus.Pass)]
    [InlineData(true, ModelCode.MediatorDescendant, ModelStatus.Fail)]
    public void TheGraphDecidesWhetherADescendantIsForbidden(bool followsMediator, ModelCode code, ModelStatus status)
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var m = builder.Observed("m");
        var d = builder.Observed("d");
        var y = builder.Observed("y");
        var question = builder.Arrow(t, m).Arrow(m, y).Arrow(followsMediator ? m : t, d).Build().TotalEffect(t, y);
        var result = question.CheckOutcome(Spec("t", "d"));
        Assert.Equal(status, result.Report.Status);
        Assert.Equal(code, Assert.Single(result.Report.Diagnostics).Code);
    }

    private static RegressionSpec Spec(params string[] inputs)
    {
        var design = new DesignMatrixBuilder().Intercept();
        foreach (var input in inputs)
        {
            design.Continuous<double>(input, [0, 1, 0]);
        }

        return new RegressionSpec(design.Build(), Response.Gaussian(Series.Create([2d, 1, 3], name: "y")), Link.Identity);
    }
}
