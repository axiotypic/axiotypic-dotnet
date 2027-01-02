// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

public sealed class OutcomeBindingTests
{
    private static readonly MainEffect Treatment = Formula.Continuous<int>("t");
    private static readonly MainEffect Baseline = Formula.Continuous<int>("s");
    private static readonly RegressionFormula Recipe = Formula.Bernoulli("y").On(Formula.Intercept + Treatment + Baseline);

    [Fact]
    public void PostTreatmentInputBlocksThePlanButLeavesThePassingReportIntact()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var y = builder.AddObservedVariable("y");
        var s = builder.AddObservedVariable("s");
        builder.AddArrow(t, y);
        builder.AddArrow(t, s);
        var question = builder.Build().TotalEffect(t, y);
        var frame = Frame();
        var binding = question.BindOutcome(Recipe, frame);
        Assert.True(binding.Report.Passed);
        Assert.Equal([s], binding.Report.Formula!.Variables);
        Assert.Contains(binding.Report.Diagnostics, d => d.Code == ModelCode.TreatmentDescendant);
        var finding = Reject(binding, ModelCode.PostTreatmentInput);
        Assert.Equal([s], finding.Variables);
        Assert.Equal("s", finding.SourceName);
    }

    [Fact]
    public void SupportIsCheckedForJointStrataEvenWhenEachMarginalHasBothLevels()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var y = builder.AddObservedVariable("y");
        var a = builder.AddObservedVariable("s");
        var b = builder.AddObservedVariable("b");
        builder.AddArrow(t, y);
        builder.AddArrow(a, y);
        builder.AddArrow(b, y);
        var graph = builder.Build();
        var frame = Frame();
        frame.Add(Series.Create([0, 1, 1, 0], name: "b"));
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Treatment + Baseline + Formula.Continuous<int>("b"));
        var binding = graph.TotalEffect(t, y).BindOutcome(recipe, frame);
        Assert.True(binding.Report.Passed);
        var finding = Reject(binding, ModelCode.EmptyStratum, BindingStatus.Failed);
        Assert.Equal(0, finding.Row);
        Assert.Equal([a, b], finding.Variables);
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(2, 1, 0, 1)]
    public void OneOrThreeLevelsCannotSupportABinaryComparison(int first, int second, int third, int fourth)
    {
        var frame = Frame();
        frame["t"] = Series.Create([first, second, third, fourth]);
        var binding = Question().BindOutcome(Recipe, frame);
        Assert.True(binding.Report.Passed);
        Assert.Equal("t", Reject(binding, ModelCode.NonBinaryTreatment, BindingStatus.Failed).SourceName);
    }

    [Fact]
    public void ACoarseEncodingCannotTurnTwoDifferentTreatmentsIntoTheSameIntervention()
    {
        var frame = Frame();
        const long First = 1L << 53;
        frame["t"] = Series.Create([First, First + 1, First, First + 1]);
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<long>("t") + Baseline);
        var binding = Question().BindOutcome(recipe, frame);
        Assert.True(binding.Report.Passed);
        Assert.Equal("t", Reject(binding, ModelCode.UnsupportedTerm, BindingStatus.Passed).SourceName);
        Assert.Equal("The data could not be verified. Treatment support passed its check.", Verdict(binding));

        // A failed graph check must not hide the problem.
        var mismatch = Question().AdjustFor().BindOutcome(recipe, frame);
        Assert.Contains(mismatch.Report.Diagnostics, d => d.Code == ModelCode.SetMismatch);
        Assert.Equal("t", Reject(mismatch, ModelCode.UnsupportedTerm, BindingStatus.Passed).SourceName);
    }

    [Fact]
    public void AnUnrepresentableGaussianContrastPreventsAPlan()
    {
        var frame = Frame();
        frame["t"] = Series.Create([-double.MaxValue, double.MaxValue, -double.MaxValue, double.MaxValue]);
        var recipe = Formula.Gaussian<int>("y").On(Formula.Intercept + Formula.Continuous<double>("t") + Baseline);
        var binding = Question().BindOutcome(recipe, frame);
        Assert.True(binding.Report.Passed);
        var finding = Reject(binding, ModelCode.UnsupportedTerm, BindingStatus.Passed);
        Assert.Equal(ModelSeverity.Unverified, finding.Severity);
        Assert.Equal("t", finding.SourceName);
    }

    [Fact]
    public void AnInteractionThatRoundsToZeroDiffersFromAnExactCancellation()
    {
        DataFrame frame = [
            Series.Create([0d, double.Epsilon, 0, double.Epsilon, 0, double.Epsilon], name: "t"),
            Series.Create([1, 1, 0, 0, 0, 0], name: "s"),
            Series.Create([0, 1, 1, 0, 1, 0], name: "y")
        ];
        var terms = Formula.Continuous<double>("t") * Baseline;
        var recipe = Formula.Gaussian<int>("y").On(Formula.Intercept + terms);
        var question = Question();
        // The interaction weight is double.Epsilon / 3. Rounding it to zero would discard
        // the effect of the interaction even with a very large coefficient.
        var binding = question.BindOutcome(recipe, frame);
        Assert.True(binding.Report.Passed);
        Reject(binding, ModelCode.UnsupportedTerm, BindingStatus.Passed);

        frame["s"] = Series.Create([1, 1, -1, -1, 0, 0]);
        var plan = question.BindOutcome(recipe, frame).RequirePlan();
        Assert.Equal(0, plan.Compare(double.Epsilon, 0d).MeanDifferenceContrast!.RowSpan(0)[3]);
    }

    [Fact]
    public void ASetMismatchDoesNotHideMissingTreatmentSupport()
    {
        var frame = Frame();
        frame["t"] = Series.Create([0, 0, 1, 1]);
        var binding = Question().AdjustFor().BindOutcome(Recipe, frame);
        Assert.Contains(binding.Report.Diagnostics, d => d.Code == ModelCode.SetMismatch);
        Reject(binding, ModelCode.EmptyStratum, BindingStatus.Failed);
    }

    [Fact]
    public void MissingInputsAreReportedWithoutDroppingOrImputingRows()
    {
        var frame = Frame();
        frame["s"] = Series.Create<NaInt<int>>([0, 0, NaInt<int>.Na, 1]);
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Treatment + Formula.Continuous<NaInt<int>>("s"));
        var binding = Question().BindOutcome(recipe, frame);
        var finding = Reject(binding, ModelCode.MissingValues);
        Assert.Same(finding, Assert.Single(binding.Report.Diagnostics, d => d.Code == ModelCode.MissingValues));
        Assert.Equal("s", finding.SourceName);
        Assert.Equal(2, finding.Row);
        Assert.Equal(4, binding.Report.Specification.Design.RowCount);
    }

    [Fact]
    public void AGroupedCountOrAnAbsentTreatmentCannotSupplyAPlan()
    {
        var frame = Frame();
        var question = Question();
        var grouped = Formula.Binomial("y", 2).On(Formula.Intercept + Treatment + Baseline);
        var binding = question.BindOutcome(grouped, frame);
        Assert.Equal(ModelResult.Unverified, binding.Report.Result);
        Reject(binding, ModelCode.UnsupportedTerm);

        var absent = question.BindOutcome(Formula.Bernoulli("y").On(Formula.Intercept + Baseline), frame);
        Assert.Contains(absent.Report.Diagnostics, d => d.Code == ModelCode.TreatmentAbsent);
        NoPlan(absent);
        NotEvaluated(absent);
    }

    [Fact]
    public void AnAbsentTreatmentWithOneLevelIsNotReportedAsSupported()
    {
        var frame = Frame();
        frame["t"] = Series.Create([0, 0, 0, 0]);
        var binding = Question().BindOutcome(Formula.Bernoulli("y").On(Formula.Intercept + Baseline), frame);

        Assert.Contains(binding.Report.Diagnostics, d => d.Code == ModelCode.TreatmentAbsent);
        NotEvaluated(binding);
        NoPlan(binding);
        Assert.StartsWith("No comparison plan. Check the graph and data reports for TreatmentAbsent.\n",
            Assert.Throws<OutcomeBindingException>(binding.RequirePlan).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnotherFindingWithAnAbsentTreatmentKeepsItsStatusAndSaysThatSupportWasNotChecked()
    {
        var frame = Frame();
        frame["s"] = Series.Create<NaInt<int>>([0, 0, NaInt<int>.Na, 1]);
        var question = Question();
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<NaInt<int>>("s"));
        var missing = question.BindOutcome(recipe, frame);
        Reject(missing, ModelCode.MissingValues);
        Assert.Equal("The data failed the checks. Treatment support was not checked.", Verdict(missing));

        var counts = question.BindOutcome(Formula.Poisson("y").On(Formula.Intercept + Baseline), Frame());
        Reject(counts, ModelCode.UnsupportedTerm);
        Assert.Equal("The data could not be verified. Treatment support was not checked.", Verdict(counts));
    }

    [Fact]
    public void AFailureTakesPrecedenceOverAnUnverifiedFinding()
    {
        var frame = Frame();
        frame["s"] = Series.Create<NaInt<int>>([0, 0, NaInt<int>.Na, 1]);
        var recipe = Formula.Poisson("y").On(Formula.Intercept + Treatment + Formula.Continuous<NaInt<int>>("s"));
        var report = Question().BindOutcome(recipe, frame).DataReport;
        Assert.Equal([ModelCode.MissingValues, ModelCode.UnsupportedTerm], report.Diagnostics.Select(d => d.Code));
        Assert.Equal(BindingStatus.Failed, report.Status);
        Assert.Equal(BindingStatus.NotEvaluated, report.TreatmentSupport);
    }

    [Fact]
    public void GaussianOutcomesUseTheSameSupportCheckAndTheOriginalScoreScale()
    {
        var frame = Frame();
        var question = Question();
        var recipe = Formula.Gaussian<int>("y").On(Formula.Intercept + Treatment * Baseline);
        var comparison = question.BindOutcome(recipe, frame).RequirePlan().Compare(1, 0);
        var coefficients = comparison.Plan.Specification.Design.Schema.BindCoefficients([-10, 8, 30, -4]);
        var rows = comparison.Predict(coefficients);
        Assert.Equal([5.0, 11.0, 6.0], rows.Select(row => row.Value));
        Assert.All(rows, row => Assert.Equal(EffectInterval.None, row.Interval));

        frame["t"] = Series.Create([0, 1, 0, 0]);
        var unsupported = question.BindOutcome(recipe, frame);
        Assert.True(unsupported.Report.Passed);
        Assert.Equal(2, Reject(unsupported, ModelCode.EmptyStratum, BindingStatus.Failed).Row);
    }

    [Fact]
    public void ASharedInterceptCannotRoundAwayASmallGaussianDifference()
    {
        var recipe = Formula.Gaussian<int>("y").On(Formula.Intercept + Treatment);
        var comparison = Question().BindOutcome(recipe, Frame()).RequirePlan().Compare(1, 0);
        var coefficients = comparison.Plan.Specification.Design.Schema.BindCoefficients([1e17, 1]);
        var rows = comparison.Predict(coefficients);
        Assert.Equal(rows[0].Value, rows[1].Value);
        Assert.Equal(1, rows[2].Value);
    }

    [Fact]
    public void UnsupportedOutcomesAndContinuousBaselineMeasurementsHaveNoPlan()
    {
        var frame = Frame();
        var question = Question();
        var counts = Formula.Poisson("y").On(Formula.Intercept + Treatment + Baseline);
        var response = question.BindOutcome(counts, frame);
        Assert.True(response.Report.Passed);
        Assert.Equal("y", Reject(response, ModelCode.UnsupportedTerm).SourceName);

        frame["s"] = Series.Create([1.3, 1.3, 2.5, 2.5]);
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Treatment + Formula.Continuous<double>("s"));
        var binding = question.BindOutcome(recipe, frame);
        Assert.True(binding.Report.Passed);
        Assert.Equal("s", Reject(binding, ModelCode.UnsupportedTerm).SourceName);
    }

    [Fact]
    public void InvalidMappingsFailAtBindingAndAnExplicitSetCannotHideAnExtraInput()
    {
        var question = Question();
        var frame = Frame();
        var foreign = new DagBuilder().AddObservedVariable("t");
        var names = VariableMap.Create().Map(foreign, "t");
        Assert.Throws<ArgumentException>(() => question.BindOutcome(Recipe, frame, names));
        var ambiguous = VariableMap.Create().Map(question.Outcome, "s");
        Assert.Throws<ArgumentException>(() => question.BindOutcome(Recipe, frame, ambiguous));

        var binding = question.AdjustFor().BindOutcome(Recipe, frame);
        Assert.Contains(binding.Report.Diagnostics, d => d.Code == ModelCode.SetMismatch);
        Assert.True(binding.DataReport.Passed);
        Assert.Equal(BindingStatus.Passed, binding.DataReport.Status);
        Assert.Equal(BindingStatus.Passed, binding.DataReport.TreatmentSupport);
        Assert.Equal("The data passed the checks.", Verdict(binding));
        NoPlan(binding);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnsupportedQuestionsKeepTheSameDiagnosticEvenWithMatchingColumns(bool latentTreatment)
    {
        var builder = new DagBuilder();
        var t = latentTreatment ? builder.AddLatentVariable("t") : builder.AddObservedVariable("t");
        var y = latentTreatment ? builder.AddObservedVariable("y") : builder.AddLatentVariable("y");
        builder.AddArrow(t, y);
        var question = builder.Build().TotalEffect(t, y);
        var frame = Frame();
        var check = question.CheckOutcome(Recipe.Bind(frame));
        var binding = question.BindOutcome(Recipe, frame);
        var actual = Assert.Single(binding.Report.Diagnostics);
        Assert.Equal(ModelCode.LatentEndpoint, actual.Code);
        Assert.Same(Assert.Single(check.Diagnostics).Adjustment, actual.Adjustment);
        NoPlan(binding);
        NotEvaluated(binding);
        var invalid = VariableMap.Create().Map(t, "y");
        Assert.Throws<ArgumentException>("map", () => question.BindOutcome(Recipe, frame, invalid));
        Assert.Throws<ArgumentException>("map", () => question.CheckOutcome(Recipe.Bind(frame), invalid));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALatentEndpointDoesNotHideAMissingRow(bool latentTreatment)
    {
        var builder = new DagBuilder();
        var t = latentTreatment ? builder.AddLatentVariable("t") : builder.AddObservedVariable("t");
        var y = latentTreatment ? builder.AddObservedVariable("y") : builder.AddLatentVariable("y");
        var baseline = builder.AddObservedVariable("baseline");
        builder.AddArrow(t, y);
        builder.AddArrow(baseline, y);
        var question = builder.Build().TotalEffect(t, y);
        var map = VariableMap.Create().Map(baseline, "s");
        var frame = Frame();
        frame["s"] = Series.Create<NaInt<int>>([0, 0, NaInt<int>.Na, 1]);
        var terms = Formula.Intercept + Treatment + Formula.Continuous<NaInt<int>>("s");

        var binding = question.BindOutcome(Formula.Bernoulli("y").On(terms), frame, map);
        Assert.Equal(ModelCode.LatentEndpoint, Assert.Single(binding.Report.Diagnostics).Code);
        var finding = Reject(binding, ModelCode.MissingValues);
        Assert.Equal([baseline], finding.Variables);
        Assert.Equal("s", finding.SourceName);
        Assert.Equal(2, finding.Row);
        Assert.Equal("The data failed the checks. Treatment support was not checked.", Verdict(binding));

        var counts = question.BindOutcome(Formula.Poisson("y").On(terms), frame, map);
        Assert.Equal(ModelCode.LatentEndpoint, Assert.Single(counts.Report.Diagnostics).Code);
        Assert.Equal([ModelCode.MissingValues, ModelCode.UnsupportedTerm], counts.DataReport.Diagnostics.Select(d => d.Code));
        Assert.Equal(BindingStatus.Failed, counts.DataReport.Status);
        Assert.Equal(BindingStatus.NotEvaluated, counts.DataReport.TreatmentSupport);
        NoPlan(counts);
    }

    [Fact]
    public void AContinuousInputOutsideTheGraphStopsTheCheckOfSupport()
    {
        var frame = Frame();
        frame.Add(Series.Create([1.3, 1.3, 2.5, 2.5], name: "x"));
        var x = Formula.Continuous<double>("x");
        var question = Question();
        var binding = question.BindOutcome(Formula.Bernoulli("y").On(Formula.Intercept + Treatment + x), frame);
        Assert.Contains(binding.Report.Diagnostics, d => d.Code == ModelCode.UnknownInput);
        var finding = Reject(binding, ModelCode.UnsupportedTerm);
        Assert.Empty(finding.Variables);
        Assert.Equal("x", finding.SourceName);

        // Without the treatment, the unknown input could be the treatment under another name.
        var absent = question.BindOutcome(Formula.Bernoulli("y").On(Formula.Intercept + x), frame);
        Assert.Contains(absent.Report.Diagnostics, d => d.Code == ModelCode.UnknownInput);
        Assert.Contains(absent.Report.Diagnostics, d => d.Code == ModelCode.TreatmentAbsent);
        NoPlan(absent);
        NotEvaluated(absent);
    }

    [Fact]
    public void AnEmptyAdjustmentSetUsesOneStratumAndIgnoresUnrelatedColumns()
    {
        var frame = Frame();
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Treatment);
        var plan = Question().BindOutcome(recipe, frame).RequirePlan();
        Assert.Empty(plan.Report.Formula!.Variables);
        Assert.Equal(4, plan.Compare(1, 0).TreatedRows.RowCount);
    }

    // Without a support result, the finding must have stopped the check of treatment support.
    private static ModelDiagnostic Reject(OutcomeBinding binding, ModelCode code,
        BindingStatus support = BindingStatus.NotEvaluated)
    {
        NoPlan(binding);
        Assert.False(binding.DataReport.Passed);
        var finding = Assert.Single(binding.DataReport.Diagnostics);
        Assert.Equal(code, finding.Code);
        Assert.Equal(code == ModelCode.UnsupportedTerm ? BindingStatus.Unverified : BindingStatus.Failed, binding.DataReport.Status);
        Assert.Equal(support, binding.DataReport.TreatmentSupport);
        return finding;
    }

    private static void NotEvaluated(OutcomeBinding binding)
    {
        Assert.False(binding.DataReport.Passed);
        Assert.Empty(binding.DataReport.Diagnostics);
        Assert.Equal(BindingStatus.NotEvaluated, binding.DataReport.Status);
        Assert.Equal(BindingStatus.NotEvaluated, binding.DataReport.TreatmentSupport);
        Assert.Equal("The data checks are incomplete. Treatment support was not checked. The graph report gives the reason.",
            Verdict(binding));
    }

    private static string Verdict(OutcomeBinding binding) => binding.DataReport.ToString().Split('\n')[0];

    private static void NoPlan(OutcomeBinding binding)
    {
        Assert.False(binding.TryGetPlan(out var plan));
        Assert.Null(plan);
        var failure = Assert.Throws<OutcomeBindingException>(binding.RequirePlan);
        Assert.Same(binding, failure.Binding);
    }

    private static DataFrame Frame() => [
        Series.Create([0, 1, 0, 1], name: "t"),
        Series.Create([0, 0, 1, 1], name: "s"),
        Series.Create([0, 1, 1, 0], name: "y")
    ];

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

    [Theory]
    [InlineData(new[] { 0d, 1, 0, 1 }, new[] { 0d, 1, 2, 1 }, true, "'y'")]
    [InlineData(new[] { 0d, 1, 0, 1 }, new[] { 0d, 1, -1, 1 }, true, "'y'")]
    [InlineData(new[] { 0d, 1, 0, 1 }, new[] { 0d, 1, double.PositiveInfinity, 1 }, false, "'y'")]
    [InlineData(new[] { 0d, double.PositiveInfinity, 0, 1 }, new[] { 0d, 1, 0, 1 }, false, "'t'")]
    [InlineData(new double[0], new double[0], true, "no rows")]
    [InlineData(new double[0], new double[0], false, "no rows")]
    public void AnErrorInTheDataNamesTheFrame(double[] treatment, double[] outcome, bool bernoulli, string detail)
    {
        DataFrame frame = [
            Series.Create(treatment, name: "t"),
            bernoulli ? Series.Create(outcome.Select(v => (int)v).ToArray(), name: "y") : Series.Create(outcome, name: "y")
        ];
        var terms = Formula.Intercept + Formula.Continuous<double>("t");
        var recipe = bernoulli ? Formula.Bernoulli("y").On(terms) : Formula.Gaussian("y").On(terms);
        var question = Question();
        Check(() => question.BindOutcome(recipe, frame));
        Check(() => question.AdjustFor().BindOutcome(recipe, frame));

        void Check(Func<OutcomeBinding> bind)
        {
            var error = Assert.Throws<ArgumentException>("frame", bind);
            Assert.Contains(detail, error.Message, StringComparison.Ordinal);
            // The message names one parameter, and it is the caller's.
            Assert.Equal(2, error.Message.Split("(Parameter '").Length);
        }
    }
}
