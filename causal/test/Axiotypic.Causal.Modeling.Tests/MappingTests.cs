// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

public sealed class MappingTests
{
    [Fact]
    public void EquivalentDesignsKeepEncodedSourcesSeparateFromIdenticalDisplayLabels()
    {
        var builder = new DagBuilder();
        var treatment = builder.AddObservedVariable("treatment");
        var age = builder.AddObservedVariable("age");
        var group = builder.AddObservedVariable("group");
        var literal = builder.AddObservedVariable("a:b");
        var outcome = builder.AddObservedVariable("outcome");
        builder.AddArrow(treatment, outcome);
        builder.AddArrow(age, treatment);
        builder.AddArrow(age, outcome);
        builder.AddArrow(group, outcome);
        builder.AddArrow(literal, outcome);
        var graph = builder.Build();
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
            Assert.Equal([treatment, age, group, literal], odds.References.Select(r => r.Variable));
            Assert.Equal(10d, odds.References.Single(r => r.Variable == age).Value);
            Assert.Equal("B", odds.References.Single(r => r.Variable == group).Value);
        }
    }

    [Fact]
    public void DiagnosticMessagesEscapeDataAndKeepTheOriginalValuesInTheReport()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var group = builder.AddObservedVariable("group\nname");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        builder.AddArrow(group, y);
        var question = builder.Build().TotalEffect(t, y);
        const string Level = "first\u001b[2J";
        var design = new DesignMatrixBuilder().Intercept().Continuous<int>("t", [0, 1])
            .Categorical<string>("s", [Level, "second"], [Level, "second"], Coding.Treatment(Level))
            .Interaction("t", "s").Build();
        var spec = new RegressionSpec(design, Response.Bernoulli(Series.Create([0, 1], name: "y")), Link.Logit);
        var check = question.CheckOutcome(spec, VariableMap.Create().Map(group, "s")).WithUnverifiedInput("extra\rinput");

        var reference = Assert.Single(check.Diagnostics.First(d => d.Code == ModelCode.TreatmentInteraction).References);
        Assert.Equal(Level, reference.Value);
        Assert.Equal("extra\rinput", check.Diagnostics[^1].SourceName);
        Assert.DoesNotContain(reference.Description, char.IsControl);
        Assert.All(check.Diagnostics, diagnostic => Assert.DoesNotContain(diagnostic.Message, char.IsControl));
    }

    [Fact]
    public void LogitReadsReferencesForWideIntegerAndCharacterColumnsWithMissingValueSupport()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var s = builder.AddObservedVariable("s");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        builder.AddArrow(s, y);
        var question = builder.Build().TotalEffect(t, y);
        NaValue<char> a = 'A';
        NaValue<char> b = 'B';
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous<NaInt<Int128>>("t", [Int128.Zero, Int128.One], Center.Mean)
            .Categorical<NaValue<char>>("s", [a, b], [a, b], Coding.Treatment(b)).Build();
        var spec = new RegressionSpec(design, Response.Bernoulli(Series.Create([0, 1], name: "y")), Link.Logit);
        var check = question.CheckOutcome(spec);

        Assert.True(check.Passed);
        var odds = Assert.Single(check.Diagnostics);
        Assert.Equal(0.5, Assert.Single(odds.References, r => r.Variable == t).Value);
        Assert.Equal(b, Assert.Single(odds.References, r => r.Variable == s).Value);
    }

    [Fact]
    public void ACalendarDateCanBeTheReferenceOfAnInteractionEvenWhenTheColumnAllowsMissingValues()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var day = builder.AddObservedVariable("day");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        builder.AddArrow(day, y);
        var question = builder.Build().TotalEffect(t, y);
        var leapDay = new DateOnly(2024, 2, 29);
        Check(leapDay.AddDays(-1), leapDay);
        Check<NaValue<DateOnly>>(leapDay.AddDays(-1), leapDay);

        void Check<T>(T first, T second) where T : notnull, IEquatable<T>
        {
            DataFrame frame = [
                Series.Create([0, 1, 0, 1], name: "t"),
                Series.Create([first, first, second, second], name: "day"),
                Series.Create([0, 1, 1, 0], name: "y")
            ];
            var dates = Formula.Categorical("day", Coding.Treatment(second), [first, second]);
            var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<int>("t") * dates);
            var plan = question.BindOutcome(recipe, frame).RequirePlan();
            var interaction = Assert.Single(plan.Report.Diagnostics, d => d.Code == ModelCode.TreatmentInteraction);
            var reference = Assert.Single(interaction.References);
            Assert.Equal(second, reference.Value);
            Assert.Equal("day = 2024-02-29", reference.Description);
        }
    }

    [Fact]
    public void LogitNamesTheTreatmentReferenceAndCenterEvenWithoutAnInteraction()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var age = builder.AddObservedVariable("age");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        builder.AddArrow(age, y);
        var graph = builder.Build();
        var design = new DesignMatrixBuilder().Intercept()
            .Categorical<char>("arm", ['A', 'B', 'A', 'B'], ['A', 'B'], Coding.Treatment('B'))
            .Continuous<int>("age", [1, 2, 3, 4], Center.Mean).Build();
        var spec = new RegressionSpec(design, Response.Bernoulli(Series.Create([0, 1, 1, 0], name: "y")), Link.Logit);
        var check = graph.TotalEffect(t, y).CheckOutcome(spec, VariableMap.Create().Map(t, "arm"));

        Assert.True(check.Passed);
        var odds = Assert.Single(check.Diagnostics);
        Assert.Equal(ModelCode.ConditionalOddsRatio, odds.Code);
        Assert.Equal(Link.Logit, odds.Scale);
        Assert.Equal("arm", odds.SourceName);
        Assert.Equal('B', Assert.Single(odds.References, r => r.Variable == t).Value);
        Assert.Equal(2.5, Assert.Single(odds.References, r => r.Variable == age).Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADeclaredLatentVariableGetsOneFindingEvenWhenAbsent(bool included)
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var u = builder.AddLatentVariable("u");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        var design = new DesignMatrixBuilder().Continuous<int>("t", [0, 1]);
        if (included)
        {
            design.Continuous<int>("u", [1, 0]);
        }

        var spec = new RegressionSpec(design.Build(), Response.Gaussian(Series.Create([1d, 2], name: "y")), Link.Identity);
        var check = question.AdjustFor(u).CheckOutcome(spec);
        Assert.Equal(ModelResult.Fail, check.Result);
        Assert.Null(check.Formula);
        var latent = Assert.Single(check.Diagnostics, d => d.Code == ModelCode.LatentInput);
        Assert.Equal([u], latent.Variables);
        Assert.Equal(!included, check.Diagnostics.Any(d => d.Code == ModelCode.SetMismatch));
    }

    [Fact]
    public void AnUnreadableInteractionReferenceStaysUnverifiedOnTheLogitScale()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var group = builder.AddObservedVariable("group");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        builder.AddArrow(group, y);
        var graph = builder.Build();
        var a = new GroupKey(1);
        var b = new GroupKey(2);
        var design = new DesignMatrixBuilder().Intercept().Continuous<int>("t", [0, 1, 0, 1])
            .Categorical<GroupKey>("group", [a, b, a, b], [a, b], Coding.Treatment(b)).Interaction("t", "group").Build();
        var spec = new RegressionSpec(design, Response.Bernoulli(Series.Create([0, 1, 1, 0], name: "y")), Link.Logit);

        var check = graph.TotalEffect(t, y).CheckOutcome(spec);
        Assert.Equal(ModelResult.Unverified, check.Result);
        Assert.Null(check.Formula);
        var unsupported = Assert.Single(check.Diagnostics, d => d.Code == ModelCode.UnsupportedTerm);
        Assert.Same(design.Schema.Interaction("t", "group"), unsupported.Term);
        Assert.Equal([group], unsupported.Variables);
        var odds = Assert.Single(check.Diagnostics, d => d.Code == ModelCode.ConditionalOddsRatio);
        Assert.Same(t, Assert.Single(odds.References).Variable);
    }

    private readonly record struct GroupKey(int Id);

    [Fact]
    public void MapsAreOneToOneAndCheckedAgainstTheCurrentGraph()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var x = builder.AddObservedVariable("x");
        var y = builder.AddObservedVariable("y");
        var foreign = new DagBuilder().AddObservedVariable("x");
        builder.AddArrow(t, y);
        var graph = builder.Build();
        var question = graph.TotalEffect(t, y);
        var spec = new RegressionSpec(new DesignMatrixBuilder().Continuous<int>("t", [0, 1]).Build(),
            Response.Gaussian(Series.Create([1d, 2], name: "y")), Link.Identity);
        var original = VariableMap.Create();
        var map = original.Map(x, "X");
        Assert.Throws<ArgumentException>("sourceName", () => map.Map(t, "X"));
        Assert.Throws<ArgumentException>("variable", () => map.Map(x, "other"));
        Assert.Throws<ArgumentException>("variable", () => map.Map(x, "X"));
        Assert.Throws<ArgumentNullException>("variable", () => map.Map(null!, "other"));
        Assert.Throws<ArgumentException>(() => question.CheckOutcome(spec, original.Map(x, "t")));
        Assert.Throws<ArgumentException>(() => question.CheckOutcome(spec, original.Map(foreign, "x")));
        Assert.Throws<ArgumentException>(() => graph.CheckMechanism(foreign, spec));
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.CheckMechanism(y, spec, mode: (MechanismMode)99));
        Assert.Throws<ArgumentException>(() => question.AdjustFor(t));
        Assert.Throws<ArgumentException>(() => question.AdjustFor(y));
        Assert.Throws<ArgumentException>(() => question.AdjustFor(foreign));
        Assert.True(question.CheckOutcome(spec, original).Passed);
        Assert.Empty(question.AdjustFor().CheckOutcome(spec).Formula!.Variables);

        DagVariable[] set = [x, x];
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
        var t = builder.AddObservedVariable("t");
        var y = builder.AddObservedVariable("y");
        var u = builder.AddLatentVariable("u");
        builder.AddArrow(u, t);
        builder.AddArrow(u, y);
        builder.AddArrow(t, y);
        var graph = builder.Build();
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
        var t = builder.AddObservedVariable("t");
        var d = builder.AddObservedVariable("d");
        var m = builder.AddObservedVariable("m");
        var y = builder.AddObservedVariable("y");
        var design = new DesignMatrixBuilder().Intercept().Continuous<int>("t", [0, 1, 0, 1])
            .Continuous<int>("d", [1, 2, 3, 4], Center.At(2)).Interaction("t", "d").Build();
        var spec = new RegressionSpec(design, Response.Poisson(Series.Create([1, 2, 2, 3], name: "y")), Link.Log);
        builder.AddArrow(t, y);
        builder.AddArrow(t, d);
        var first = builder.Build().TotalEffect(t, y).CheckOutcome(spec);
        Assert.True(first.Passed);
        Assert.Contains(first.Diagnostics, d => d.Code == ModelCode.TreatmentDescendant);
        var interaction = Assert.Single(first.Diagnostics, d => d.Code == ModelCode.TreatmentInteraction);
        Assert.Equal(Link.Log, interaction.Scale);
        Assert.Equal(2d, Assert.Single(interaction.References).Value);
        Assert.DoesNotContain(first.Diagnostics, d => d.Code == ModelCode.ConditionalOddsRatio);

        builder.AddArrow(t, m);
        builder.AddArrow(m, y);
        builder.AddArrow(m, d);
        var second = builder.Build().TotalEffect(t, y).CheckOutcome(spec);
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
        var t = builder.AddObservedVariable("t");
        var d = builder.AddObservedVariable("d");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(y, d);
        builder.AddArrow(d, t);
        var question = builder.Build().TotalEffect(t, y);
        var design = new DesignMatrixBuilder().Continuous<int>("t", [0, 1]).Continuous<int>("d", [1, 0]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(Series.Create([1d, 2], name: "y")), Link.Identity);
        var check = question.CheckOutcome(spec);
        Assert.True(check.Passed);
        Assert.Equal(ModelCode.NoCausalPath, Assert.Single(check.Diagnostics).Code);
        Assert.Equal([d], check.Formula!.Variables);
    }
}
