// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Causal.Modeling;

public sealed class MappingTests
{
    [Fact]
    public void EquivalentDesignsKeepEncodedSourcesSeparateFromIdenticalDisplayLabels()
    {
        var builder = new DagBuilder();
        var treatment = builder.Observed("treatment");
        var age = builder.Observed("age");
        var group = builder.Observed("group");
        var literal = builder.Observed("a:b");
        var outcome = builder.Observed("outcome");
        var graph = builder.Arrow(treatment, outcome).Arrow(age, treatment).Arrow(age, outcome)
            .Arrow(group, outcome).Arrow(literal, outcome).Build();
        var map = VariableMap.Create().Map(treatment, "a").Map(age, "b").Map(group, "team").Map(outcome, "exam");
        var a = Series.Create([0, 1, 0, 1], name: "a");
        var b = Series.Create([8d, 10, 10, 12], name: "b");
        var team = Series.Create(["A", "B", "A", "C"], name: "team");
        var other = Series.Create([1, 0, 1, 0], name: "a:b");
        var exam = Series.Create([0, 0, 1, 1], name: "exam");
        DataFrame students = [a, b, team, other, exam];
        string[] levels = ["C", "B", "A"];
        var coding = Coding.Treatment("B");
        var t = Formula.Continuous<int>("a");
        var s = Formula.Continuous<double>("b", Center.Mean, Scale.By(2));
        var g = Formula.Categorical("team", coding, levels);
        var x = Formula.Continuous<int>("a:b");
        var recipe = Formula.Bernoulli("exam").On(Formula.Intercept + t + s + g + x +
            Formula.Interaction(t, s) + Formula.Interaction(t, g));
        var formula = recipe.Bind(students);
        var design = new DesignMatrixBuilder().Intercept().Continuous(a).Continuous(b, Center.Mean, Scale.By(2))
            .Categorical(team, coding, levels).Continuous(other).Interaction("a", "b").Interaction("a", "team").Build();
        var manual = new RegressionSpec(design, Response.Bernoulli(exam), Link.Logit);
        b[0] = 100;
        levels[1] = "changed";

        var question = graph.TotalEffect(treatment, outcome).AdjustFor(age, literal, group);
        foreach (var spec in new[] { formula, manual })
        {
            var report = question.CheckOutcome(spec, map);
            Assert.True(report.Passed);
            Assert.True(graph.CheckMechanism(outcome, spec, map).Passed);
            Assert.Equal([age, group, literal], report.Formula!.Variables);
            Assert.Equal([treatment, age, group, literal], report.Inputs);
            var ageSource = Assert.Single(report.Mapping, entry => entry.Variable == age);
            var numeric = Assert.IsType<ContinuousInput<double>>(ageSource.Input);
            Assert.Equal(10, numeric.Center);
            Assert.Equal(2, numeric.Divisor);
            var category = Assert.IsType<CategoricalInput<string>>(report.Mapping.Single(e => e.Variable == group).Input);
            Assert.Equal(["C", "B", "A"], category.Levels.Keys);
            var literalTerm = Assert.Single(report.Mapping.Single(e => e.Variable == literal).Terms);
            var interaction = Assert.Single(ageSource.Terms, term => term.Kind == TermKind.Interaction);
            Assert.Equal(literalTerm.Name, interaction.Name);
            Assert.NotSame(literalTerm, interaction);
            Assert.Equal([ModelCode.TreatmentInteraction, ModelCode.TreatmentInteraction, ModelCode.ConditionalOddsRatio],
                report.Diagnostics.Select(d => d.Code));
            Assert.All(report.Diagnostics, d => Assert.Equal(Link.Logit, d.Scale));
            var odds = report.Diagnostics[^1];
            Assert.Equal(10d, odds.References.Single(r => r.Variable == age).Value);
            Assert.Equal("B", odds.References.Single(r => r.Variable == group).Value);
        }
    }

    [Fact]
    public void MapsAreOneToOneAndCheckedAgainstTheCurrentGraph()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var x = builder.Observed("x");
        var y = builder.Observed("y");
        var foreign = new DagBuilder().Observed("x");
        var graph = builder.Arrow(t, y).Build();
        var question = graph.TotalEffect(t, y);
        var spec = new RegressionSpec(new DesignMatrixBuilder().Continuous<int>("t", [0, 1]).Build(),
            Response.Gaussian(Series.Create([1d, 2], name: "y")), Link.Identity);
        var original = VariableMap.Create();
        var map = original.Map(x, "X");
        Assert.Throws<ArgumentException>(() => map.Map(t, "X"));
        Assert.Throws<ArgumentException>(() => map.Map(x, "other"));
        Assert.Throws<ArgumentException>(() => question.CheckOutcome(spec, original.Map(x, "t")));
        Assert.Throws<ArgumentException>(() => question.CheckOutcome(spec, original.Map(foreign, "x")));
        Assert.Throws<ArgumentException>(() => graph.CheckMechanism(foreign, spec));
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.CheckMechanism(y, spec, mode: (MechanismMode)99));
        Assert.Throws<ArgumentException>(() => question.AdjustFor(t));
        Assert.Throws<ArgumentException>(() => question.AdjustFor(y));
        Assert.Throws<ArgumentException>(() => question.AdjustFor(foreign));
        Assert.True(question.CheckOutcome(spec, original).Passed);
        Assert.Empty(question.AdjustFor().CheckOutcome(spec).Formula!.Variables);

        Variable[] set = [x, x];
        var declaration = question.AdjustFor(set);
        set[0] = t;
        var mismatch = declaration.CheckOutcome(spec);
        Assert.Equal([x], mismatch.DeclaredAdjustment!);
        Assert.Equal(ModelCode.SetMismatch, Assert.Single(mismatch.Diagnostics).Code);
        Assert.Null(mismatch.Formula);
    }

    [Fact]
    public void AHiddenCommonCauseGivesNoAdjustmentSetEvenWhenTheInputHasItsName()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var y = builder.Observed("y");
        var u = builder.Latent("u");
        var graph = builder.Arrow(u, t).Arrow(u, y).Arrow(t, y).Build();
        var design = new DesignMatrixBuilder().Continuous<int>("t", [0, 1]).Continuous<int>("u", [1, 0]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(Series.Create([1d, 2], name: "y")), Link.Identity);
        var report = graph.TotalEffect(t, y).CheckOutcome(spec);
        Assert.Equal([ModelCode.LatentInput, ModelCode.NoAdjustmentSet], report.Diagnostics.Select(d => d.Code));
        Assert.Equal(ModelCode.LatentInput, Assert.Single(graph.CheckMechanism(y, spec).Diagnostics).Code);
        Assert.Null(report.Formula);
    }

    [Fact]
    public void TheGraphDistinguishesHarmlessAndForbiddenDescendantsOnTheSameDesign()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var d = builder.Observed("d");
        var m = builder.Observed("m");
        var y = builder.Observed("y");
        var design = new DesignMatrixBuilder().Intercept().Continuous<int>("t", [0, 1, 0, 1])
            .Continuous<int>("d", [1, 2, 3, 4], Center.At(2)).Interaction("t", "d").Build();
        var spec = new RegressionSpec(design, Response.Poisson(Series.Create([1, 2, 2, 3], name: "y")), Link.Log);
        var first = builder.Arrow(t, y).Arrow(t, d).Build().TotalEffect(t, y).CheckOutcome(spec);
        Assert.True(first.Passed);
        Assert.Contains(first.Diagnostics, d => d.Code == ModelCode.TreatmentDescendant);
        var interaction = Assert.Single(first.Diagnostics, d => d.Code == ModelCode.TreatmentInteraction);
        Assert.Equal(Link.Log, interaction.Scale);
        Assert.Equal(2d, Assert.Single(interaction.References).Value);
        Assert.DoesNotContain(first.Diagnostics, d => d.Code == ModelCode.ConditionalOddsRatio);

        var second = builder.Arrow(t, m).Arrow(m, y).Arrow(m, d).Build().TotalEffect(t, y).CheckOutcome(spec);
        Assert.False(second.Passed);
        var failures = second.Diagnostics.Where(d => d.Severity == ModelSeverity.Failure).ToArray();
        Assert.Equal([ModelCode.MediatorDescendant, ModelCode.OpenedCollider], failures.Select(d => d.Code));
        Assert.Equal([m, d], failures[0].Adjustment!.Path);
        Assert.Equal([t, d, m, y], failures[1].Adjustment!.Path);
    }

    [Fact]
    public void ReverseCausationKeepsTheNoPathAdvisoryAndStillChecksThePredictors()
    {
        var builder = new DagBuilder();
        var t = builder.Observed("t");
        var d = builder.Observed("d");
        var y = builder.Observed("y");
        var question = builder.Arrow(y, d).Arrow(d, t).Build().TotalEffect(t, y);
        var design = new DesignMatrixBuilder().Continuous<int>("t", [0, 1]).Continuous<int>("d", [1, 0]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(Series.Create([1d, 2], name: "y")), Link.Identity);
        var check = question.CheckOutcome(spec);
        Assert.True(check.Passed);
        Assert.Equal(ModelCode.NoCausalPath, Assert.Single(check.Diagnostics).Code);
        Assert.Equal([d], check.Formula!.Variables);
    }
}
