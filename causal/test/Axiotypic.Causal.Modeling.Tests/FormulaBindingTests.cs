// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

public sealed class FormulaBindingTests
{
    private static readonly MainEffect Treatment = Formula.Continuous<int>("t");
    private static readonly MainEffect Baseline = Formula.Continuous<int>("s");

    [Theory]
    [InlineData("found")]
    [InlineData("checked")]
    [InlineData("listed")]
    [InlineData("optimal")]
    public void ACheckedSetGivesTheSameComparisonAsTheDeclaredSetWithAliasesAndAnInteraction(string origin)
    {
        var builder = new DagBuilder();
        var prior = builder.AddObservedVariable("prior");
        var tutoring = builder.AddObservedVariable("tutoring");
        var passed = builder.AddObservedVariable("passed");
        builder.AddArrow(prior, tutoring);
        builder.AddArrow(prior, passed);
        builder.AddArrow(tutoring, passed);
        var question = builder.Build().TotalEffect(tutoring, passed);
        var adjustment = origin switch
        {
            "found" => question.FindAdjustmentSet().Formula!,
            "checked" => question.CheckAdjustment(prior).Formula!,
            "listed" => Assert.Single(question.MinimalAdjustmentSets(1, TestContext.Current.CancellationToken).Sets),
            _ => question.OptimalAdjustmentSet().Formula!
        };
        var map = VariableMap.Create().Map(prior, "s").Map(tutoring, "t").Map(passed, "y");
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Treatment * Baseline);

        var binding = BindBothWays(adjustment, recipe, Frame(), map);

        Assert.Equal([prior], binding.Report.DeclaredAdjustment);
        Assert.Equal([prior], binding.Report.Formula!.Variables);
        Assert.Contains(binding.Report.Diagnostics, d => d.Code == ModelCode.TreatmentInteraction);
        // The log odds are 0, ln 3, 0 and ln 3 - ln 3 for the cells (s, t) = (0, 0), (0, 1), (1, 0) and (1, 1).
        // Tutoring raises the probability from 1/2 to 3/4 in the first half of the rows and not at all in the second.
        var plan = binding.RequirePlan();
        var coefficients = plan.Specification.Design.Schema.BindCoefficients([0, Math.Log(3), 0, -Math.Log(3)]);
        var rows = plan.Compare(1, 0).Predict(coefficients);
        Assert.Equal(0.5, rows[0].Value, 12);
        Assert.Equal(0.625, rows[1].Value, 12);
        Assert.Equal(0.125, rows[2].Value, 12);
    }

    [Fact]
    public void AnEmptyCheckedSetGivesAPlanWithNoOtherPredictors()
    {
        var question = Question();
        var adjustment = question.FindAdjustmentSet().Formula!;
        Assert.Empty(adjustment.Variables);

        var binding = BindBothWays(adjustment, Formula.Bernoulli("y").On(Formula.Intercept + Treatment), Frame());

        Assert.NotNull(binding.Report.DeclaredAdjustment);
        Assert.Empty(binding.Report.DeclaredAdjustment);
        Assert.Empty(binding.RequirePlan().Report.Formula!.Variables);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnOmittedOrExtraInputIsAMismatchEvenWhenThePredictorsAreAnotherValidSet(bool omitted)
    {
        var question = Question();
        var baseline = question.Graph.Variables.Single(v => v.Id == "s");
        var adjustment = omitted ? question.CheckAdjustment(baseline).Formula! : question.CheckAdjustment().Formula!;
        var recipe = Formula.Bernoulli("y").On(omitted ? Formula.Intercept + Treatment : Formula.Intercept + Treatment + Baseline);

        // The question alone accepts either model, so only the checked set can rule it out.
        Assert.True(question.BindOutcome(recipe, Frame()).TryGetPlan(out _));
        var binding = BindBothWays(adjustment, recipe, Frame());

        var failure = Assert.Single(binding.Report.Diagnostics, d => d.Severity == ModelSeverity.Failure);
        Assert.Equal(ModelCode.SetMismatch, failure.Code);
        Assert.Equal([baseline], failure.Variables);
        Assert.Equal(BindingStatus.Passed, binding.DataReport.Status);
        NoPlan(binding);
    }

    [Fact]
    public void AnInputOutsideTheGraphOrAnotherOutcomeFailsTheGraphReport()
    {
        var adjustment = Question().CheckAdjustment().Formula!;
        var frame = Frame();
        frame.Add(Series.Create([0, 1, 1, 0], name: "x"));
        var terms = Formula.Intercept + Treatment;

        var unknown = BindBothWays(adjustment, Formula.Bernoulli("y").On(terms + Formula.Continuous<int>("x")), frame);
        Assert.Contains(unknown.Report.Diagnostics, d => d.Code == ModelCode.UnknownInput && d.SourceName == "x");
        Assert.DoesNotContain(unknown.Report.Diagnostics, d => d.Code == ModelCode.SetMismatch);
        NoPlan(unknown);

        var wrong = BindBothWays(adjustment, Formula.Bernoulli("x").On(terms), frame);
        Assert.Contains(wrong.Report.Diagnostics, d => d.Code == ModelCode.ResponseMismatch);
        NoPlan(wrong);
    }

    [Fact]
    public void AMissingTreatmentIsNotReplacedByTheCheckedSet()
    {
        var question = Question();
        var adjustment = question.CheckAdjustment(question.Graph.Variables.Single(v => v.Id == "s")).Formula!;
        var binding = BindBothWays(adjustment, Formula.Bernoulli("y").On(Formula.Intercept + Baseline), Frame());
        Assert.Contains(binding.Report.Diagnostics, d => d.Code == ModelCode.TreatmentAbsent);
        Assert.Equal(BindingStatus.NotEvaluated, binding.DataReport.Status);
        NoPlan(binding);
    }

    [Fact]
    public void AMapWithForeignOrAmbiguousNamesIsRefused()
    {
        var question = Question();
        var adjustment = question.CheckAdjustment().Formula!;
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Treatment);
        // The same IDs in another graph are still different variables.
        var foreign = VariableMap.Create().Map(Question().Treatment, "t");
        Assert.Throws<ArgumentException>("map", () => adjustment.BindOutcome(recipe, Frame(), foreign));
        var ambiguous = VariableMap.Create().Map(question.Outcome, "s");
        Assert.Throws<ArgumentException>("map", () => adjustment.BindOutcome(recipe, Frame(), ambiguous));
    }

    [Fact]
    public void APassingGraphReportDoesNotHideAFaultInTheData()
    {
        var question = Question();
        var adjustment = question.CheckAdjustment(question.Graph.Variables.Single(v => v.Id == "s")).Formula!;
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Treatment + Baseline);

        var frame = Frame();
        frame["t"] = Series.Create([0, 1, 0, 0]);
        var finding = DataFault(adjustment, recipe, frame, ModelCode.EmptyStratum, BindingStatus.Failed);
        Assert.Equal(2, finding.Row);

        frame["t"] = Series.Create([0, 1, 2, 1]);
        DataFault(adjustment, recipe, frame, ModelCode.NonBinaryTreatment, BindingStatus.Failed);

        // Both values have the same double, so the design cannot tell the two treatments apart.
        const long First = 1L << 53;
        frame["t"] = Series.Create([First, First + 1, First, First + 1]);
        var coarse = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<long>("t") + Baseline);
        DataFault(adjustment, coarse, frame, ModelCode.UnsupportedTerm, BindingStatus.Unverified);

        frame = Frame();
        frame["s"] = Series.Create([1.3, 1.3, 2.5, 2.5]);
        var continuous = Formula.Bernoulli("y").On(Formula.Intercept + Treatment + Formula.Continuous<double>("s"));
        DataFault(adjustment, continuous, frame, ModelCode.UnsupportedTerm, BindingStatus.Unverified);
    }

    [Fact]
    public void AMissingValueFailsBothReports()
    {
        var question = Question();
        var adjustment = question.CheckAdjustment(question.Graph.Variables.Single(v => v.Id == "s")).Formula!;
        var frame = Frame();
        frame["s"] = Series.Create<NaInt<int>>([0, 0, NaInt<int>.Na, 1]);
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Treatment + Formula.Continuous<NaInt<int>>("s"));
        var binding = BindBothWays(adjustment, recipe, frame);
        var finding = Assert.Single(binding.DataReport.Diagnostics);
        Assert.Equal(ModelCode.MissingValues, finding.Code);
        Assert.Equal(2, finding.Row);
        Assert.Same(finding, Assert.Single(binding.Report.Diagnostics, d => d.Code == ModelCode.MissingValues));
        NoPlan(binding);
    }

    [Fact]
    public void ACheckedSetWithATreatmentDescendantStillHasNoPlan()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var y = builder.AddObservedVariable("y");
        var s = builder.AddObservedVariable("s");
        builder.AddArrow(t, y);
        builder.AddArrow(t, s);
        var question = builder.Build().TotalEffect(t, y);
        var adjustment = question.CheckAdjustment(s).Formula!;
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Treatment + Baseline);
        DataFault(adjustment, recipe, Frame(), ModelCode.PostTreatmentInput, BindingStatus.Failed);
    }

    [Fact]
    public void ErrorsNameTheParameterOfTheCaller()
    {
        var adjustment = Question().CheckAdjustment().Formula!;
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Treatment);
        AdjustmentFormula missing = null!;
        Assert.Throws<ArgumentNullException>("adjustment", () => missing.BindOutcome(recipe, Frame()));
        Assert.Throws<ArgumentNullException>("formula", () => adjustment.BindOutcome(null!, Frame()));
        Assert.Throws<ArgumentNullException>("frame", () => adjustment.BindOutcome(recipe, null!));
        Assert.Throws<ArgumentException>("frame", () => adjustment.BindOutcome(recipe, new DataFrame()));
    }

    [Fact]
    public void TheBinderOfAQuestionKeepsOneMethodSoThatItsTypeCanBeInferred()
    {
        // This does not compile if OutcomeBinder has a second BindOutcome.
        var bind = OutcomeBinder.BindOutcome;
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Treatment);
        Assert.True(bind(Question(), recipe, Frame()).TryGetPlan(out _));
    }

    private static ModelDiagnostic DataFault(AdjustmentFormula adjustment, RegressionFormula recipe, DataFrame frame,
        ModelCode code, BindingStatus status)
    {
        var binding = BindBothWays(adjustment, recipe, frame);
        Assert.True(binding.Report.Passed);
        Assert.Equal(status, binding.DataReport.Status);
        NoPlan(binding);
        var finding = Assert.Single(binding.DataReport.Diagnostics);
        Assert.Equal(code, finding.Code);
        return finding;
    }

    // Binds from the formula and from the declared set, and requires the same reports and plan.
    private static OutcomeBinding BindBothWays(AdjustmentFormula adjustment, RegressionFormula recipe, DataFrame frame,
        VariableMap? map = null)
    {
        var direct = adjustment.BindOutcome(recipe, frame, map);
        var declared = adjustment.Question.AdjustFor(adjustment.Variables).BindOutcome(recipe, frame, map);

        Assert.Same(adjustment.Question, direct.Report.Question);
        Assert.Equal(declared.Report.Result, direct.Report.Result);
        Assert.Equal(declared.Report.DeclaredAdjustment, direct.Report.DeclaredAdjustment);
        Assert.Equal(declared.Report.Formula?.Variables, direct.Report.Formula?.Variables);
        Assert.Equal(Sources(declared), Sources(direct));
        Assert.Equal(declared.Report.ToString(), direct.Report.ToString());
        Assert.Equal(declared.DataReport.Status, direct.DataReport.Status);
        Assert.Equal(declared.DataReport.TreatmentSupport, direct.DataReport.TreatmentSupport);
        Assert.Equal(declared.DataReport.ToString(), direct.DataReport.ToString());

        Assert.Equal(declared.TryGetPlan(out var expected), direct.TryGetPlan(out var actual));
        if (expected is not null && actual is not null)
        {
            Assert.Same(direct.Report, actual.Report);
            Assert.Equal(expected.Target, actual.Target);
            Assert.Equal(expected.TreatmentLevels, actual.TreatmentLevels);
            var (first, second) = (expected.Compare(1, 0), actual.Compare(1, 0));
            Equal(first.TreatedRows, second.TreatedRows);
            Equal(first.ControlRows, second.ControlRows);
        }

        return direct;

        static IEnumerable<(string, SourceRole, DagVariable?)> Sources(OutcomeBinding binding) =>
            binding.Report.Mapping.Select(source => (source.Name, source.Role, source.Variable));

        static void Equal(DesignMatrix expected, DesignMatrix actual)
        {
            Assert.Equal(expected.RowCount, actual.RowCount);
            for (int i = 0; i < expected.RowCount; i++)
            {
                Assert.Equal(expected.RowSpan(i), actual.RowSpan(i));
            }
        }
    }

    private static void NoPlan(OutcomeBinding binding)
    {
        Assert.False(binding.TryGetPlan(out _));
        Assert.Same(binding, Assert.Throws<OutcomeBindingException>(binding.RequirePlan).Binding);
    }

    private static DataFrame Frame() => [
        Series.Create([0, 1, 0, 1], name: "t"),
        Series.Create([0, 0, 1, 1], name: "s"),
        Series.Create([0, 1, 1, 0], name: "y")
    ];

    // Both the empty set and {s} are valid, so a mismatch can come only from the set that was checked.
    private static TotalEffectQuestion Question()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var y = builder.AddObservedVariable("y");
        var s = builder.AddObservedVariable("s");
        builder.AddArrow(t, y);
        builder.AddArrow(s, y);
        return builder.Build().TotalEffect(t, y);
    }
}
