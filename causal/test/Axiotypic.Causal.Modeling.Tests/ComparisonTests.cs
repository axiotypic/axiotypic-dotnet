// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

public sealed class ComparisonTests
{
    [Fact]
    public void TheTutoringComparisonUsesAllTwoHundredStudentsInBothDirections()
    {
        var builder = new DagBuilder();
        var prior = builder.AddObservedVariable("prior");
        var tutoring = builder.AddObservedVariable("tutoring");
        var passed = builder.AddObservedVariable("passed");
        builder.AddArrow(prior, tutoring);
        builder.AddArrow(prior, passed);
        builder.AddArrow(tutoring, passed);
        var question = builder.Build().TotalEffect(tutoring, passed);
        var map = VariableMap.Create().Map(prior, "s").Map(tutoring, "t").Map(passed, "y");
        var treatment = Formula.Continuous<int>("t");
        var baseline = Formula.Continuous<int>("s");
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + treatment * baseline);
        var t = new int[200];
        var s = new int[200];
        var y = new int[200];
        // The four counts and pass rates in the tutoring table, in baseline then treatment order.
        Array.Fill(t, 1, 20, 80);
        Array.Fill(t, 1, 180, 20);
        Array.Fill(s, 1, 100, 100);
        Array.Fill(y, 1, 0, 4);
        Array.Fill(y, 1, 20, 32);
        Array.Fill(y, 1, 100, 56);
        Array.Fill(y, 1, 180, 16);
        DataFrame students = [Series.Wrap(t, "t"), Series.Wrap(s, "s"), Series.Wrap(y, "y")];
        DagVariable[] requested = [prior, prior];
        var adjusted = question.AdjustFor(requested);
        Array.Fill(requested, tutoring);
        var binding = adjusted.BindOutcome(recipe, students, map);
        Array.Fill(t, 9);
        Array.Fill(s, 9);
        Array.Clear(y);
        students.Clear();

        Assert.True(binding.Report.Passed);
        Assert.True(binding.DataReport.Passed);
        Assert.True(binding.TryGetPlan(out var plan));
        Assert.Same(plan, binding.RequirePlan());
        Assert.Same(binding.Report, plan.Report);
        Assert.Equal([prior], plan.Report.DeclaredAdjustment);
        Assert.Equal([prior], plan.Report.Formula!.Variables);
        Assert.Equal(108, Assert.IsType<BinomialResponse>(plan.Specification.Response).Successes.ToArray().Sum());
        Assert.Equal([SeriesValue.FromInt32(0), SeriesValue.FromInt32(1)], plan.TreatmentLevels);
        var comparison = plan.Compare(treated: 1, control: 0);
        Assert.Equal(200, comparison.TreatedRows.RowCount);
        Assert.Equal(200, comparison.ControlRows.RowCount);
        Assert.Same(plan.Specification.Design.Schema, comparison.TreatedRows.Schema);
        Assert.Same(plan.Specification.Design.Schema, comparison.ControlRows.Schema);

        // Invert the four hand-calculated cell probabilities for a saturated logistic model.
        static double Logit(double p) => Math.Log(p / (1 - p));
        var coefficients = plan.Specification.Design.Schema.BindCoefficients([
            Logit(0.2), Logit(0.4) - Logit(0.2), Logit(0.7) - Logit(0.2),
            Logit(0.8) - Logit(0.7) - Logit(0.4) + Logit(0.2)
        ]);
        var estimates = comparison.Predict(coefficients);
        Assert.Equal([EffectMeasure.ControlProbability, EffectMeasure.TreatedProbability, EffectMeasure.ProbabilityDifference],
            estimates.Select(row => row.Measure));
        Assert.Equal(0.45, estimates[0].Value, 12);
        Assert.Equal(0.60, estimates[1].Value, 12);
        Assert.Equal(0.15, estimates[2].Value, 12);
        Assert.All(estimates, row =>
        {
            Assert.Equal("tutoring = 1", row.Treated);
            Assert.Equal("tutoring = 0", row.Control);
            Assert.Equal("All 200 training rows, equally weighted", row.Target);
            Assert.Equal(EffectInterval.None, row.Interval);
            Assert.Null(row.Lower);
            Assert.Null(row.Upper);
        });

        var reverse = plan.Compare(0, 1);
        Assert.Same(comparison.ControlRows, reverse.TreatedRows);
        Assert.Same(comparison.TreatedRows, reverse.ControlRows);
        var reversed = reverse.Predict(coefficients);
        Assert.Equal(estimates[0].Value, reversed[1].Value);
        Assert.Equal(estimates[1].Value, reversed[0].Value);
        Assert.Equal(-estimates[2].Value, reversed[2].Value);
    }

    [Fact]
    public void CenteringAndInteractionsUseTheTrainingSchemaAndTheOriginalRowWeights()
    {
        var question = Question();
        DataFrame frame = [
            Series.Create([5, 2, 5, 2, 5], name: "t"),
            Series.Create([1, 1, 1, 0, 0], name: "s"),
            Series.Create([0, 1, 0, 1, 0], name: "y")
        ];
        var t = Formula.Continuous<int>("t", Center.Mean, Scale.By(2));
        var s = Formula.Continuous<int>("s");
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + t * s);
        var plan = question.BindOutcome(recipe, frame).RequirePlan();
        var comparison = plan.Compare(5, 2);
        // Center = 19 / 5. Refitting separately would give two constant columns of zero.
        Assert.Equal(0.6, comparison.TreatedRows[0, 1], 13);
        Assert.Equal(-0.9, comparison.ControlRows[0, 1], 13);
        Assert.Equal(0.6, comparison.TreatedRows[0, 3], 13);
        Assert.Equal(0, comparison.TreatedRows[4, 3]);
        var coefficients = plan.Specification.Design.Schema.BindCoefficients([0, 0, Math.Log(3), 0]);
        var result = comparison.Predict(coefficients);
        Assert.Equal(0.65, result[0].Value, 13);
        Assert.Equal(0, result[2].Value);
        var foreign = recipe.Bind(frame).Design.Schema.BindCoefficients([0, 0, 0, 0]);
        Assert.Throws<ArgumentException>(() => comparison.Predict(foreign));
        Assert.Throws<ArgumentException>("treated", () => plan.Compare(1, 2));
        Assert.Throws<ArgumentException>("control", () => plan.Compare(5, 0));
        Assert.Throws<ArgumentException>("control", () => plan.Compare(2, 2));
        Assert.Throws<ArgumentException>("treated", () => plan.Compare(5d, 2));
    }

    [Fact]
    public void OnlyObservedTreatmentLevelsCanBeUsedEvenWithAnotherDeclaredLevel()
    {
        DataFrame frame = [
            Series.Create(["yes", "no", "no", "yes"], name: "t"),
            Series.Create(["A", "A", "B", "B"], name: "s"),
            Series.Create([1, 0, 0, 1], name: "y")
        ];
        var t = Formula.Categorical("t", Coding.Treatment("no"), ["no", "yes", "maybe"]);
        var s = Formula.Categorical("s", Coding.Treatment("B"), ["A", "B"]);
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + t * s);
        var plan = Question().BindOutcome(recipe, frame).RequirePlan();
        var comparison = plan.Compare("yes", "no");
        Assert.Equal(1, comparison.TreatedRows[0, 1]);
        Assert.Equal(0, comparison.ControlRows[0, 1]);
        Assert.Equal(1, comparison.TreatedRows[0, 4]);
        Assert.Equal(0, comparison.TreatedRows[3, 4]);
        Assert.Throws<ArgumentException>(() => plan.Compare("yes", "maybe"));
    }

    [Fact]
    public void TreatmentAliasesUseTheTwoObservedCategories()
    {
        var levels = CategorySet.Create(new HashSet<string>(["no", "yes", "maybe"], StringComparer.OrdinalIgnoreCase));
        DataFrame frame = [
            Series.Create(["yes", "NO", "no", "YES"], name: "t", categories: levels),
            Series.Create([0, 0, 1, 1], name: "s"),
            Series.Create([1, 0, 0, 1], name: "y")
        ];
        var t = Formula.Categorical<string>("t", Coding.Treatment("no"), ["no", "yes", "maybe"]);
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + t + Formula.Continuous<int>("s"));
        var plan = Question().BindOutcome(recipe, frame).RequirePlan();
        Assert.Equal([SeriesValue.FromString("yes"), SeriesValue.FromString("NO")], plan.TreatmentLevels);
        var comparison = plan.Compare("YES", "no");
        Assert.Same(plan.Compare("yes", "NO").TreatedRows, comparison.TreatedRows);
        Assert.Equal(1, comparison.TreatedRows[2, 1]);
        Assert.Equal(0, comparison.ControlRows[2, 1]);
        Assert.Throws<ArgumentException>("control", () => plan.Compare("yes", "YES"));
        Assert.Throws<ArgumentException>("control", () => plan.Compare("yes", "maybe"));

        frame["t"] = Series.Create(["yes", "YES", "yes", "YES"], categories: levels);
        var oneLevel = Question().BindOutcome(recipe, frame);
        Assert.False(oneLevel.TryGetPlan(out _));
        Assert.Equal(ModelCode.NonBinaryTreatment, Assert.Single(oneLevel.DataReport.Diagnostics).Code);
    }

    [Fact]
    public void BaselineAliasesShareSupportWithinEachFittedCategory()
    {
        var levels = CategorySet.Create(new HashSet<string>(["A", "B"], StringComparer.OrdinalIgnoreCase));
        DataFrame frame = [
            Series.Create([0, 1, 1, 0], name: "t"),
            Series.Create(["A", "a", "B", "b"], name: "s", categories: levels),
            Series.Create([0, 1, 1, 0], name: "y")
        ];
        var s = Formula.Categorical<string>("s", Coding.Sum(), ["A", "B"]);
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<int>("t") + s);
        var question = Question();
        Assert.True(question.BindOutcome(recipe, frame).TryGetPlan(out _));
        frame["t"] = Series.Create([0, 0, 1, 1]);
        var binding = question.BindOutcome(recipe, frame);
        Assert.False(binding.TryGetPlan(out _));
        Assert.Equal(ModelCode.EmptyStratum, Assert.Single(binding.DataReport.Diagnostics).Code);
    }

    [Fact]
    public void ATimestampInteractionKeepsTheExactReferenceLevel()
    {
        var first = DateTimeOffset.UnixEpoch;
        var second = first.AddTicks(1);
        DataFrame frame = [
            Series.Create([0, 1, 0, 1], name: "t"),
            Series.Create([first, first, second, second], name: "s"),
            Series.Create([0, 1, 1, 0], name: "y")
        ];
        var s = Formula.Categorical("s", Coding.Treatment(second), [first, second]);
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<int>("t") * s);
        var plan = Question().BindOutcome(recipe, frame).RequirePlan();
        var interaction = Assert.Single(plan.Report.Diagnostics, d => d.Code == ModelCode.TreatmentInteraction);
        var reference = Assert.Single(interaction.References);
        Assert.Equal(second, reference.Value);
        Assert.Equal("s = 1970-01-01T00:00:00.0000001+00:00", reference.Description);
    }

    [Fact]
    public void ATimeOffsetAloneCannotDistinguishTwoInterventions()
    {
        // The categories distinguish offsets, but SeriesValue keeps only the instant.
        var first = DateTimeOffset.UnixEpoch;
        var second = first.ToOffset(TimeSpan.FromHours(1));
        var exact = EqualityComparer<DateTimeOffset>.Create((x, y) => x.EqualsExact(y), x => x.GetHashCode());
        var levels = CategorySet.Create(new HashSet<DateTimeOffset>([first, second], exact));
        DataFrame frame = [
            Series.Create([first, second, first, second], name: "t", categories: levels),
            Series.Create([0, 0, 1, 1], name: "s"),
            Series.Create([1, 0, 0, 1], name: "y")
        ];
        var t = Formula.Categorical("t", Coding.Treatment(first), [first, second]);
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + t + Formula.Continuous<int>("s"));
        var binding = Question().BindOutcome(recipe, frame);
        Assert.True(binding.Report.Passed);
        Assert.False(binding.TryGetPlan(out _));
        Assert.Equal(ModelCode.UnsupportedTerm, Assert.Single(binding.DataReport.Diagnostics).Code);
    }

    [Fact]
    public void InterventionLabelsDistinguishTimestampsOneTickApart()
    {
        var first = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var second = first.AddTicks(1);
        DataFrame frame = [
            Series.Create([first, second, first, second], name: "t"),
            Series.Create([0, 0, 1, 1], name: "s"),
            Series.Create([1, 0, 0, 1], name: "y")
        ];
        var t = Formula.Categorical("t", Coding.Treatment(first), [first, second]);
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + t + Formula.Continuous<int>("s"));
        var plan = Question().BindOutcome(recipe, frame).RequirePlan();
        var beta = plan.Specification.Design.Schema.BindCoefficients([0, 1, 0]);
        var rows = plan.Compare(second, first).Predict(beta);
        Assert.All(rows, row => Assert.NotEqual(row.Treated, row.Control));
    }

    [Fact]
    public void APositiveContrastSurvivesCancellationBetweenStrata()
    {
        DataFrame frame = [
            Series.Create([0, 1, 0, 1, 0, 1], name: "t"),
            Series.Create(["a", "a", "b", "b", "c", "c"], name: "s"),
            Series.Create([0, 1, 1, 0, 1, 0], name: "y")
        ];
        var t = Formula.Continuous<int>("t");
        var s = Formula.Categorical("s", Coding.Treatment("a"), ["a", "b", "c"]);
        var plan = Question().BindOutcome(Formula.Bernoulli("y").On(Formula.Intercept + t * s), frame).RequirePlan();
        var beta = plan.Specification.Design.Schema.BindCoefficients([0, 40, -48, 0, -39, -80]);
        // The first and last paired differences round to +0.5 and -0.5. Only the middle pair remains.
        double expected = (Math.Exp(-47) - Math.Exp(-48)) / 3;
        var effect = plan.Compare(1, 0).Predict(beta);
        Assert.InRange(Math.Abs(effect[2].Value / expected - 1), 0, 1e-13);
    }

    [Fact]
    public void AProbabilityDifferenceSurvivesWhenBothMeansRoundToOne()
    {
        var plan = LogitPlan();
        var beta = plan.Specification.Design.Schema.BindCoefficients([40, 1, 0]);
        var rows = plan.Compare(1, 0).Predict(beta);
        Assert.Equal(1, rows[0].Value);
        Assert.Equal(1, rows[1].Value);
        // At these logits 1 - p differs from exp(-logit) by less than one part in 10^16.
        double expected = Math.Exp(-40) - Math.Exp(-41);
        Assert.InRange(Math.Abs(rows[2].Value / expected - 1), 0, 1e-13);
        Assert.Equal(-rows[2].Value, plan.Compare(0, 1).Predict(beta)[2].Value);
    }

    [Fact]
    public void NearlyEqualLogitsKeepTheirDifferenceNearZero()
    {
        var plan = LogitPlan();
        var beta = plan.Specification.Design.Schema.BindCoefficients([0, 1e-17, 0]);
        var rows = plan.Compare(1, 0).Predict(beta);
        // The slope of the inverse logit at zero is 1/4. The first omitted term is cubic.
        Assert.InRange(Math.Abs(rows[2].Value / 2.5e-18 - 1), 0, 1e-13);
    }

    [Fact]
    public void ASharedInterceptCannotHideSmallTreatmentAndInteractionTerms()
    {
        DataFrame frame = [
            Series.Create([0, 1, 0, 1], name: "t"),
            Series.Create([0, 0, 1, 1], name: "s"),
            Series.Create([0, 1, 0, 1], name: "y")
        ];
        var terms = Formula.Continuous<int>("t") * Formula.Continuous<int>("s");
        var plan = Question().BindOutcome(Formula.Bernoulli("y").On(Formula.Intercept + terms), frame).RequirePlan();
        var beta = plan.Specification.Design.Schema.BindCoefficients([Math.Log(3), 1e-18, 0, 2e-18]);
        // Both strata start at probability 3/4. Their logit changes average 2e-18, so the
        // first-order probability change is (3/4)(1/4) times that, with error below 1e-35.
        var rows = plan.Compare(1, 0).Predict(beta);
        Assert.Equal(rows[0].Value, rows[1].Value);
        Assert.Equal(3.75e-19, rows[2].Value, 1e-32);
        Assert.Equal(-rows[2].Value, plan.Compare(0, 1).Predict(beta)[2].Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OpposingBaselineTermsLeaveTheTreatmentContributionInEachPrediction(bool gaussian)
    {
        DataFrame frame = [
            Series.Create([1, 2], name: "t"),
            Series.Create([1, 1], name: "s"),
            Series.Create([0, 1], name: "y")
        ];
        var terms = Formula.Intercept + Formula.Continuous<int>("t") + Formula.Continuous<int>("s");
        var recipe = gaussian ? Formula.Gaussian<int>("y").On(terms) : Formula.Bernoulli("y").On(terms);
        var plan = Question().BindOutcome(recipe, frame).RequirePlan();
        // The intercept cancels the last term. Adding 1 to the intercept first rounds it away.
        var beta = plan.Specification.Design.Schema.BindCoefficients([1e16, 1, -1e16]);
        var rows = plan.Compare(2, 1).Predict(beta);
        double control = gaussian ? 1 : 1 / (1 + Math.Exp(-1));
        double treated = gaussian ? 2 : 1 / (1 + Math.Exp(-2));
        Assert.Equal(control, rows[0].Value, 1e-15);
        Assert.Equal(treated, rows[1].Value, 1e-15);
        Assert.Equal(treated - control, rows[2].Value, 1e-15);
    }

    [Fact]
    public void OpposingTreatmentTermsKeepTheInteractionInTheGaussianContrast()
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var s = builder.AddObservedVariable("s");
        var u = builder.AddObservedVariable("u");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        builder.AddArrow(s, y);
        builder.AddArrow(u, y);
        var question = builder.Build().TotalEffect(t, y);
        DataFrame frame = [
            Series.Create([0, 1], name: "t"),
            Series.Create([1, 1], name: "s"),
            Series.Create([1, 1], name: "u"),
            Series.Create([0, 1], name: "y")
        ];
        var treatment = Formula.Continuous<int>("t");
        var terms = treatment * Formula.Continuous<int>("s") + treatment * Formula.Continuous<int>("u");
        var plan = question.BindOutcome(Formula.Gaussian<int>("y").On(terms), frame).RequirePlan();
        // The main effect cancels the interaction with u. Only the interaction with s remains.
        var beta = plan.Specification.Design.Schema.BindCoefficients([1e16, 0, 1, 0, -1e16]);
        var rows = plan.Compare(1, 0).Predict(beta);
        Assert.Equal(1, rows[2].Value);
        Assert.Equal([0d, 1d], rows.Take(2).Select(row => row.Value));
    }

    [Fact]
    public void ALinearPredictorCanOverflowOnlyBeforeTheLastTerm()
    {
        DataFrame frame = [
            Series.Create([0, 1], name: "t"),
            Series.Create([1, 1], name: "s"),
            Series.Create([0, 1], name: "y")
        ];
        var terms = Formula.Intercept + Formula.Continuous<int>("t") + Formula.Continuous<int>("s");
        var plan = Question().BindOutcome(Formula.Gaussian<int>("y").On(terms), frame).RequirePlan();
        var schema = plan.Specification.Design.Schema;
        var comparison = plan.Compare(1, 0);
        var beta = schema.BindCoefficients([double.MaxValue, double.MaxValue, -double.MaxValue]);
        var rows = comparison.Predict(beta);
        Assert.Equal([0d, double.MaxValue, double.MaxValue], rows.Select(row => row.Value));

        var overflow = schema.BindCoefficients([double.MaxValue, double.MaxValue, 0]);
        Assert.Throws<OverflowException>(() => comparison.Predict(overflow));
    }

    [Fact]
    public void AnOverflowingTreatmentDifferenceKeepsTheChangeBetweenRoundedLogits()
    {
        DataFrame frame = [
            Series.Create([-double.MaxValue, double.MaxValue], name: "t"),
            Series.Create([0, 0], name: "s"),
            Series.Create([0, 1], name: "y")
        ];
        var terms = Formula.Continuous<double>("t") + Formula.Continuous<int>("s");
        var plan = Question().BindOutcome(Formula.Bernoulli("y").On(Formula.Intercept + terms), frame).RequirePlan();
        var beta = plan.Specification.Design.Schema.BindCoefficients([40, double.Epsilon, 0]);
        // Each logit rounds to 40. Its logistic slope differs from exp(-40) by less than one part
        // in 10^16, and the logit change is twice the treatment term.
        double expected = 2 * (double.Epsilon * double.MaxValue) * Math.Exp(-40);
        var forward = plan.Compare(double.MaxValue, -double.MaxValue).Predict(beta);
        var reverse = plan.Compare(-double.MaxValue, double.MaxValue).Predict(beta);
        Assert.InRange(Math.Abs(forward[2].Value / expected - 1), 0, 1e-13);
        Assert.Equal(-forward[2].Value, reverse[2].Value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OverflowingPredictorsKeepTheFiniteTreatmentDifference(bool gaussian)
    {
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("t");
        var s = builder.AddObservedVariable("s");
        var u = builder.AddObservedVariable("u");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(t, y);
        builder.AddArrow(s, y);
        builder.AddArrow(u, y);
        var question = builder.Build().TotalEffect(t, y);
        DataFrame frame = [
            Series.Create([0, 3], name: "t"),
            Series.Create([1, 1], name: "s"),
            Series.Create([2, 2], name: "u"),
            Series.Create([0, 1], name: "y")
        ];
        var terms = Formula.Intercept + Formula.Continuous<int>("t") * Formula.Continuous<int>("s")
            + Formula.Continuous<int>("u");
        var recipe = gaussian ? Formula.Gaussian<int>("y").On(terms) : Formula.Bernoulli("y").On(terms);
        var plan = question.BindOutcome(recipe, frame).RequirePlan();
        // The baseline cancels after overflowing. The treatment slopes add to -1, but multiplying
        // each by three first rounds the two products to equal magnitudes.
        var beta = plan.Specification.Design.Schema.BindCoefficients(
            [1e308, 6_500_000_000_000_002, 1e308, -6_500_000_000_000_003, -1e308]);
        var rows = plan.Compare(3, 0).Predict(beta);
        double control = gaussian ? 0 : 0.5;
        double treated = gaussian ? -3 : 1 / (1 + Math.Exp(3));
        Assert.Equal(control, rows[0].Value, 1e-15);
        Assert.Equal(treated, rows[1].Value, 1e-15);
        Assert.Equal(treated - control, rows[2].Value, 1e-15);
    }

    [Fact]
    public void OpposingGaussianInteractionsPreserveTheMiddleStratum()
    {
        const long Large = 100_000_000_000_000_000;
        DataFrame frame = [
            Series.Create([0, 1, 0, 1, 0, 1], name: "t"),
            Series.Create([Large, Large, 1, 1, -Large, -Large], name: "s"),
            Series.Create([0, 1, 1, 0, 1, 0], name: "y")
        ];
        var terms = Formula.Continuous<int>("t") * Formula.Continuous<long>("s");
        var plan = Question().BindOutcome(Formula.Gaussian<int>("y").On(Formula.Intercept + terms), frame).RequirePlan();
        var beta = plan.Specification.Design.Schema.BindCoefficients([0, 0, 0, 1]);
        var rows = plan.Compare(1, 0).Predict(beta);
        Assert.Equal(0, rows[0].Value);
        Assert.Equal(1d / 3, rows[1].Value);
        Assert.Equal(1d / 3, rows[2].Value);
    }

    [Fact]
    public void AnOverflowingSubtotalKeepsTheMiddleStratumInAGaussianMean()
    {
        const long Large = 1L << 61;
        DataFrame frame = [
            Series.Create([0, 1, 0, 1, 0, 1], name: "t"),
            Series.Create([Large, Large, 1, 1, -Large, -Large], name: "s"),
            Series.Create([0, 1, 1, 0, 1, 0], name: "y")
        ];
        var terms = Formula.Continuous<int>("t") + Formula.Continuous<long>("s");
        var plan = Question().BindOutcome(Formula.Gaussian<int>("y").On(Formula.Intercept + terms), frame).RequirePlan();
        double slope = Math.ScaleB(1, 962);
        var beta = plan.Specification.Design.Schema.BindCoefficients([0, 0, slope]);
        // The first two predictions sum to 2^1024. The last two cancel them exactly.
        var rows = plan.Compare(1, 0).Predict(beta);
        Assert.Equal([slope / 3, slope / 3, 0], rows.Select(row => row.Value));
    }

    [Fact]
    public void AnOverflowingPairCanHaveAFiniteGaussianContrast()
    {
        double level = Math.ScaleB(1, 1022);
        DataFrame frame = [
            Series.Create([-level, level, -level, level, -level, level], name: "t"),
            Series.Create([2, 2, 1, 1, -2, -2], name: "s"),
            Series.Create([0, 1, 1, 0, 1, 0], name: "y")
        ];
        var terms = Formula.Continuous<double>("t") * Formula.Continuous<int>("s");
        var plan = Question().BindOutcome(Formula.Gaussian<int>("y").On(Formula.Intercept + terms), frame).RequirePlan();
        var beta = plan.Specification.Design.Schema.BindCoefficients([0, 0, 0, Math.ScaleB(1, -1023)]);

        // The outer strata give design differences of +/- 2^1024. They cancel, leaving the
        // middle stratum's difference of 2^1023 with weight 1/3. The slope is subnormal.
        var forward = plan.Compare(level, -level);
        var reverse = plan.Compare(-level, level);
        Assert.Equal(2 * level / 3, forward.MeanDifferenceContrast!.RowSpan(0)[3]);
        Assert.Equal(-2 * level / 3, reverse.MeanDifferenceContrast!.RowSpan(0)[3]);
        Assert.Equal([-1d / 6, 1d / 6, 1d / 3], forward.Predict(beta).Select(row => row.Value));
        Assert.Equal([1d / 6, -1d / 6, -1d / 3], reverse.Predict(beta).Select(row => row.Value));
    }

    [Fact]
    public void ASubnormalGaussianContrastKeepsItsSignInBothDirections()
    {
        DataFrame frame = [
            Series.Create([0d, double.Epsilon], name: "t"),
            Series.Create([0, 0], name: "s"),
            Series.Create([0, 1], name: "y")
        ];
        var terms = Formula.Continuous<double>("t") + Formula.Continuous<int>("s");
        var plan = Question().BindOutcome(Formula.Gaussian<int>("y").On(Formula.Intercept + terms), frame).RequirePlan();
        Assert.Equal(double.Epsilon, plan.Compare(double.Epsilon, 0d).MeanDifferenceContrast!.RowSpan(0)[1]);
        Assert.Equal(-double.Epsilon, plan.Compare(0d, double.Epsilon).MeanDifferenceContrast!.RowSpan(0)[1]);
    }

    [Fact]
    public void ExtremeTreatmentLevelsCanGiveFiniteLogits()
    {
        DataFrame frame = [
            Series.Create([-double.MaxValue, double.MaxValue], name: "t"),
            Series.Create([0, 0], name: "s"),
            Series.Create([0, 1], name: "y")
        ];
        var terms = Formula.Continuous<double>("t") + Formula.Continuous<int>("s");
        var plan = Question().BindOutcome(Formula.Bernoulli("y").On(Formula.Intercept + terms), frame).RequirePlan();
        var beta = plan.Specification.Design.Schema.BindCoefficients([0, Math.Log(3) / double.MaxValue, 0]);
        var rows = plan.Compare(double.MaxValue, -double.MaxValue).Predict(beta);
        // The two logits are log(3) and -log(3), even though the treatment difference overflows.
        Assert.Equal(0.5, rows[2].Value, 1e-14);
    }

    private static OutcomePlan LogitPlan()
    {
        DataFrame frame = [
            Series.Create([0, 1, 0, 1], name: "t"),
            Series.Create([0, 0, 1, 1], name: "s"),
            Series.Create([0, 1, 0, 1], name: "y")
        ];
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<int>("t") +
            Formula.Continuous<int>("s"));
        return Question().BindOutcome(recipe, frame).RequirePlan();
    }

    [Fact]
    public void BothSignsOfZeroSelectTheSameObservedLevel()
    {
        DataFrame frame = [
            Series.Create([-0d, 1, 0, 1], name: "t"),
            Series.Create([0, 0, 1, 1], name: "s"),
            Series.Create([0, 1, 0, 1], name: "y")
        ];
        var recipe = Formula.Bernoulli("y").On(Formula.Intercept + Formula.Continuous<double>("t") +
            Formula.Continuous<int>("s"));
        var plan = Question().BindOutcome(recipe, frame).RequirePlan();
        Assert.Same(plan.Compare(1d, -0d).ControlRows, plan.Compare(1d, 0d).ControlRows);
        Assert.Throws<ArgumentException>("control", () => plan.Compare(0d, -0d));
    }

    private static TotalEffectQuestion Question()
    {
        var builder = new DagBuilder();
        var s = builder.AddObservedVariable("s");
        var t = builder.AddObservedVariable("t");
        var y = builder.AddObservedVariable("y");
        builder.AddArrow(s, t);
        builder.AddArrow(s, y);
        builder.AddArrow(t, y);
        return builder.Build().TotalEffect(t, y);
    }
}
