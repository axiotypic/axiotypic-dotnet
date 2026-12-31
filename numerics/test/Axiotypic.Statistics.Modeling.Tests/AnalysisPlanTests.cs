// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling.Plans;

namespace Axiotypic.Statistics.Modeling;

public sealed class AnalysisPlanTests
{
    private static readonly double[] s_effect = [0, 0, 1, 0, 2, 0];

    [Fact]
    public void BothStudiesResolveTheSameQuantityFromDifferentRows()
    {
        var plan = ReplicationStudy.Plan();
        var original = plan.Bind(ReplicationStudy.Data(ReplicationStudy.Original, "original"), ReplicationStudy.OriginalRequest);
        var replication = plan.Bind(ReplicationStudy.Data(ReplicationStudy.Replication, "replication"), ReplicationStudy.ReplicationRequest);

        // Each study builds its own design. The weights come from docs/statistical-replication.md.
        Assert.NotSame(original.Specification.Design.Schema, replication.Specification.Design.Schema);
        foreach (var bound in new[] { original, replication })
        {
            Assert.Equal(["Intercept", "age", "group[B]", "group[C]", "age:group[B]", "age:group[C]"],
                bound.Specification.Design.Schema.Columns.Select(column => column.DisplayName));
            var effect = bound.Resolve(ReplicationStudy.Effect);
            Assert.Equal(s_effect, effect.Contrast.RowSpan(0).ToArray());
            Assert.Same(bound.Specification.Design.Schema, effect.Contrast.Schema);
            Assert.Same(plan.Estimands[0], effect.Estimand);
            Assert.False(effect.IsExtrapolation);
            Assert.Empty(bound.Notes);
        }

        // The first row of the replication is C at 10, and the first of the original is A at 8.
        Assert.Equal([1, 0, 0, 1, 0, 0], replication.Specification.Design.RowSpan(0).ToArray());
        Assert.Equal([1, -2, 0, 0, 0, 0], original.Specification.Design.RowSpan(0).ToArray());
        Assert.Equal([9, 13, 16, 11, 14, 17, 6, 9, 12], ((BinomialResponse)replication.Specification.Response).Successes.ToArray());
        Assert.Equal(["r1", "r2", "r3", "r4", "r5", "r6", "r7", "r8", "r9"], replication.RowKeys);
        Assert.Equal(9203UL, replication.Request.Seed);
        Assert.Same(plan, replication.Plan);
        Assert.Equal("replication", replication.Data.StudyId);
    }

    [Fact]
    public void TheEstimandReportsWhatTheStudyObserved()
    {
        var effect = ReplicationStudy.Plan()
            .Bind(ReplicationStudy.Data(ReplicationStudy.Replication), ReplicationStudy.ReplicationRequest)
            .Resolve(ReplicationStudy.Effect);
        foreach (var (support, group) in new[] { (effect.First, "B"), (effect.Second, "A") })
        {
            Assert.True(support.Profile.TryGetValue<string>("group", out var actual));
            Assert.Equal(group, actual);
            Assert.Equal(3, support.RowCount);
            var range = Assert.Single(support.Ranges);
            Assert.Equal(("age", 12, 10, 14), (range.Column, range.Value, range.Minimum, range.Maximum));
            Assert.True(range.IsObserved && support.IsObserved);
        }
    }

    [Fact]
    public void ReversedProfilesChangeTheSign()
    {
        var reversed = Estimand.LogOddsRatio("A-B-at-12", ReplicationStudy.At(12, "A"), ReplicationStudy.At(12, "B"));
        var bound = ReplicationStudy.Plan(effect: reversed)
            .Bind(ReplicationStudy.Data(ReplicationStudy.Original), ReplicationStudy.OriginalRequest);
        Assert.Equal([0, 0, -1, 0, -2, 0], bound.Resolve("A-B-at-12").Contrast.RowSpan(0).ToArray().Select(value => value + 0.0));
    }

    [Fact]
    public void ALearnedCenterChangesThePriorAndIsReported()
    {
        // With independent standard normal priors on the coefficients, the prior variance of the effect is the sum of the
        // squared weights. They are 1 for group B, and 12 minus the center for the change with age in group B. The mean age is
        // 10 in one study and 12 in the other.
        var plan = ReplicationStudy.Plan(Center.Mean);
        Assert.Equal(5, PriorVariance(plan.Bind(ReplicationStudy.Data(ReplicationStudy.Original), ReplicationStudy.OriginalRequest), "10"));
        Assert.Equal(1, PriorVariance(plan.Bind(ReplicationStudy.Data(ReplicationStudy.Replication), ReplicationStudy.ReplicationRequest), "12"));

        static double PriorVariance(BoundAnalysis bound, string center)
        {
            var note = Assert.Single(bound.Notes);
            Assert.Equal((RunIssueCode.TransformLearned, false, "age"), (note.Code, note.IsBlocking, note.Column));
            Assert.Contains($"gives {center}.", note.Message, StringComparison.Ordinal);
            return bound.Resolve(ReplicationStudy.Effect).UnitPriorVariance;
        }
    }

    [Fact]
    public void AFixedCenterKeepsThePriorOfTheEstimand()
    {
        var plan = ReplicationStudy.Plan();
        Assert.Equal(5, plan.Bind(ReplicationStudy.Data(ReplicationStudy.Original), ReplicationStudy.OriginalRequest)
            .Resolve(ReplicationStudy.Effect).UnitPriorVariance);
        Assert.Equal(5, plan.Bind(ReplicationStudy.Data(ReplicationStudy.Replication), ReplicationStudy.ReplicationRequest)
            .Resolve(ReplicationStudy.Effect).UnitPriorVariance);
    }

    [Theory]
    [InlineData(false, true, "divisor of 'age' from each study, and this one gives 1.7320508075688772")]
    [InlineData(true, true, "center and divisor of 'age' from each study, and this one gives 10 and 1.7320508075688772")]
    public void ALearnedDivisorIsReported(bool learnCenter, bool learnDivisor, string expected)
    {
        // Three ages 2 apart, each three times. The sum of squares is 24, and 24 / 8 is 3.
        var age = Formula.Continuous<double>("age", learnCenter ? Center.Mean : default, learnDivisor ? Scale.SampleStandardDeviation : default);
        var plan = AnalysisPlan.Create("p", Formula.Binomial("successes", "trials").On(Formula.Intercept + age))
            .WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(Estimand.LogOddsRatio("slope", Profile.Empty.With("age", 11d), Profile.Empty.With("age", 10d)));
        var bound = plan.Bind(ReplicationStudy.Data(ReplicationStudy.Original), RunRequest.Original(1));
        Assert.Contains(expected, Assert.Single(bound.Notes).Message, StringComparison.Ordinal);

        // One year is 1 / sqrt(3) of a divisor.
        Assert.Equal(1.0 / 3, bound.Resolve("slope").UnitPriorVariance, 1e-15);
    }

    [Fact]
    public void LevelsInAnotherOrderDoNotRedirectTheEstimand()
    {
        // The weights move with the coding, and the quantity stays the same.
        var age = Formula.Continuous<double>("age", Center.At(10));
        var group = Formula.Categorical("group", Coding.Treatment("C"), ["C", "B", "A"]);
        var plan = AnalysisPlan.Create("p", Formula.Binomial("successes", "trials").On(Formula.Intercept + age * group))
            .WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
            .WithEstimand(ReplicationStudy.Plan().Estimands[0]);
        var bound = plan.Bind(ReplicationStudy.Data(ReplicationStudy.Original), RunRequest.Original(1));
        Assert.Equal(["Intercept", "age", "group[B]", "group[A]", "age:group[B]", "age:group[A]"],
            bound.Specification.Design.Schema.Columns.Select(column => column.DisplayName));
        Assert.Equal([0, 0, 1, -1, 2, -2], bound.Resolve(ReplicationStudy.Effect).Contrast.RowSpan(0).ToArray());
    }

    [Fact]
    public void EachPartIsCopiedAndNothingChangesAnEarlierPlan()
    {
        string[] groups = ["A", "B", "C"];
        double[] values = [8, 10, 12];
        var grid = BinomialGrid.Create(groups, values, 10);
        groups[0] = "Z";
        values[0] = 99;
        Assert.Equal(["A", "B", "C"], grid.Groups);
        Assert.Equal([8, 10, 12], grid.Values);

        string[] levels = ["A", "B", "C"];
        var formula = Formula.Binomial("successes", "trials")
            .On(Formula.Intercept + Formula.Categorical("group", Coding.Treatment("A"), levels));
        levels[2] = "Z";
        var empty = AnalysisPlan.Create("p", formula);
        var effect = Estimand.LogOddsRatio("e", Profile.Empty.With("group", "B"), Profile.Empty.With("group", "C"));
        var full = empty.WithSample(SampleRule.RequireComplete("cell")).WithEstimand(effect);
        Assert.Empty(empty.Estimands);
        Assert.Null(empty.Sample);
        Assert.Single(full.Estimands);
        Assert.Equal("cell", full.Sample!.KeyColumn);
        Assert.Null(full.Sample.GroupColumn);

        Assert.NotSame(effect, effect.AllowExtrapolation());
        Assert.False(effect.AllowsExtrapolation);
        Assert.True(effect.AllowExtrapolation().AllowsExtrapolation);
    }

    [Fact]
    public void AProfileKeepsItsOwnValues()
    {
        var at12 = Profile.Empty.With("age", 12d);
        var b = at12.With("group", "B");
        var a = b.With("group", "A");
        Assert.Equal(["age"], at12.Names);
        Assert.Equal(["age", "group"], b.Names);
        Assert.Equal("age = 12 and group = 'B'", b.ToString());
        Assert.Equal("age = 12 and group = 'A'", a.ToString());
        Assert.True(b.TryGetValue<double>("age", out var age));
        Assert.Equal(12, age);
        Assert.False(b.TryGetValue<int>("age", out _));
        Assert.False(b.TryGetValue<double>("other", out _));
        Assert.Empty(Profile.Empty.Names);
        Assert.Throws<ArgumentException>("name", () => at12.With(" ", 1d));
        Assert.Throws<ArgumentException>("name", () => at12.With("\ud800", 1d));
        Assert.Throws<ArgumentNullException>("value", () => at12.With<string>("group", null!));
    }

    [Fact]
    public void AFormulaMustHaveAFormThatAPlanCanHold()
    {
        var age = Formula.Continuous<double>("age");
        Refuse(Formula.Gaussian("y").On(Formula.Intercept + age));
        Refuse(Formula.Poisson("y").On(Formula.Intercept + age));
        Refuse(Formula.Binomial("y", 10).On(Formula.Intercept + age));
        Refuse(Formula.Bernoulli("y").On(Formula.Intercept + age));
        Refuse(Formula.Binomial("y", "n").On(Formula.Intercept + age, offset: Formula.FixedOffset("known")));
        Refuse(Formula.Binomial("y", "n").On(Formula.Intercept + age + Formula.Varying(Formula.Intercept, Formula.Group<string>("site"))));
        Refuse(Formula.Binomial("y", "n").On(Formula.Intercept + Formula.Continuous<Int128>("x")));
        Refuse(Formula.Binomial<Int128, int>("y", "n").On(Formula.Intercept + age));
        Refuse(Formula.Binomial<int, Int128>("y", "n").On(Formula.Intercept + age));
        Refuse(Formula.Binomial("y", "n").On(Formula.Intercept + Formula.Categorical("d", levels: new[] { DateOnly.MinValue, DateOnly.MaxValue })));
        Refuse(Formula.Binomial("y\ud800", "n").On(Formula.Intercept + age));
        Refuse(Formula.Binomial("y", "n").On(Formula.Intercept + Formula.Categorical("group", levels: ["A", "\ud800"])));

        // The levels cannot come from the first study, because the next one could then have others.
        var error = Assert.Throws<ArgumentException>(() => Create(Formula.Categorical<string>("group")));
        Assert.Contains("'group'", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => Create(Formula.Categorical("group", levels: ["A", "A"])));
        Assert.Throws<ArgumentException>(() => Create(Formula.Categorical("group", Coding.Treatment("D"), ["A", "B"])));
        Assert.Throws<ArgumentException>(() => Create(Formula.Categorical("group", levels: ["A"])));

        static AnalysisPlan Create(TermSet terms) =>
            AnalysisPlan.Create("p", Formula.Binomial("y", "n").On(Formula.Intercept + terms));
        static void Refuse(RegressionFormula formula) => Assert.Throws<NotSupportedException>(() => AnalysisPlan.Create("p", formula));
    }

    [Fact]
    public void AProfileEscapesControlsInBothNamesAndValues()
    {
        var profile = Profile.Empty.With("group\u001B[31m", "A\nB").With("marker", '\u001B');
        Assert.Equal("group\\u001B[31m = 'A\\u000AB' and marker = \\u001B", profile.ToString());
        Assert.True(profile.TryGetValue<string>("group\u001B[31m", out var value));
        Assert.Equal("A\nB", value);
    }

    [Fact]
    public void AProfileMustSuitTheFormula()
    {
        var b = ReplicationStudy.At(12, "B");
        var a = ReplicationStudy.At(12, "A");
        Reject("needs a value in the first", Profile.Empty.With("group", "B"), a);
        Reject("needs a value in the second", b, Profile.Empty.With("age", 12d));
        Reject("no input 'site', which the first", b.With("site", "x"), a);
        Reject("type Double, not Int32", b.With("age", 12), a);
        Reject("type String, not Double", b.With("group", 1d), a);
        Reject("one of the levels", b.With("group", "D"), a);
        Reject("one of the levels", b.With("group", "b"), a);
        Reject("finite number", b.With("age", double.NaN), a);
        Reject("finite number", b.With("age", double.PositiveInfinity), a);
        Reject("are the same", a, ReplicationStudy.At(12, "A"));

        static void Reject(string expected, Profile first, Profile second)
        {
            var error = Assert.Throws<ArgumentException>("quantity",
                () => ReplicationStudy.Plan(effect: Estimand.LogOddsRatio("e", first, second)));
            Assert.Contains(expected, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AProfileNumberMustFitADouble()
    {
        // The file and the design both hold the number as a double.
        var count = Formula.Continuous<long>("count");
        var plan = AnalysisPlan.Create("p", Formula.Binomial("y", "n").On(Formula.Intercept + count));
        Assert.Throws<ArgumentException>("quantity", () => plan.WithEstimand(Effect((1L << 53) + 1)));
        Assert.Single(plan.WithEstimand(Effect(1L << 53)).Estimands);

        static Estimand Effect(long value) =>
            Estimand.LogOddsRatio("e", Profile.Empty.With("count", value), Profile.Empty.With("count", 0L));
    }

    [Fact]
    public void AProfileCanHaveADecimalWithAFraction()
    {
        var plan = AnalysisPlan.Create("p", Formula.Binomial("y", "n").On(Formula.Intercept + Formula.Continuous<decimal>("dose")));
        foreach (var dose in new[] { 0.1m, 0.10m, -2.7m, 12.25m, 0.30000000000000004m, 1e-20m, 123456789012.345m, 1e28m })
        {
            Assert.Single(plan.WithEstimand(Effect(dose)).Estimands);
        }

        // A double has about 17 digits, so the design would use another number.
        Assert.Throws<ArgumentException>("quantity", () => plan.WithEstimand(Effect(0.1234567890123456789m)));
        Assert.Throws<ArgumentException>("quantity", () => plan.WithEstimand(Effect(decimal.MaxValue)));

        static Estimand Effect(decimal value) =>
            Estimand.LogOddsRatio("e", Profile.Empty.With("dose", value), Profile.Empty.With("dose", 0m));
    }

    [Fact]
    public void APlanRefusesAPartThatDoesNotSuitTheFormulaOrRepeatsAnother()
    {
        var plan = AnalysisPlan.Create("p", ReplicationStudy.Formula(Center.At(10)));
        Assert.Throws<ArgumentException>("column", () => plan.WithUnit("group", "x"));
        Assert.Throws<ArgumentException>("column", () => plan.WithUnit("trials", "x"));
        Assert.Throws<ArgumentException>("column", () => plan.WithUnit("Age", "year"));
        Assert.Throws<ArgumentException>("unit", () => plan.WithUnit("age", ""));
        Assert.Throws<ArgumentException>("column", () => plan.WithUnit("age", "year").WithUnit("age", "month"));

        var rule = SampleRule.RequireComplete("cell");
        Assert.Throws<ArgumentException>("rule", () => plan.WithSample(SampleRule.RequireComplete("age")));
        Assert.Throws<ArgumentException>("rule", () => plan.WithSample(SampleRule.RequireComplete("trials")));
        Assert.Throws<ArgumentException>("rule", () => plan.WithSample(SampleRule.RequireComplete("successes")));
        Assert.Throws<ArgumentException>("rule", () => plan.WithSample(rule.RequireBinomialGrid("age", "group", "trials")));
        Assert.Throws<ArgumentException>("rule", () => plan.WithSample(rule.RequireBinomialGrid("group", "other", "trials")));
        Assert.Throws<ArgumentException>("rule", () => plan.WithSample(rule.RequireBinomialGrid("group", "age", "successes")));
        Assert.Throws<ArgumentException>("trialsColumn", () => rule.RequireBinomialGrid("group", "age", "age"));
        Assert.Throws<InvalidOperationException>(() => plan.WithSample(rule).WithSample(rule));

        var effect = Estimand.LogOddsRatio("e", ReplicationStudy.At(12, "B"), ReplicationStudy.At(12, "A"));
        Assert.Throws<ArgumentException>("quantity", () => plan.WithEstimand(effect).WithEstimand(effect));
        Assert.Throws<ArgumentException>("id", () => Estimand.LogOddsRatio("", ReplicationStudy.At(12, "B"), ReplicationStudy.At(12, "A")));
        Assert.Throws<ArgumentException>("id", () => AnalysisPlan.Create(" ", ReplicationStudy.Formula(Center.At(10))));

        var bound = ReplicationStudy.Plan().Bind(ReplicationStudy.Data(ReplicationStudy.Original), ReplicationStudy.OriginalRequest);
        Assert.Throws<ArgumentException>("id", () => bound.Resolve("b-a-at-12"));
    }

    [Fact]
    public void AGridNeedsThreeDifferentColumnsApartFromTheRowKey()
    {
        var rule = SampleRule.RequireComplete("cell");
        Assert.Throws<ArgumentException>("groupColumn", () => rule.RequireBinomialGrid("cell", "age", "trials"));
        Assert.Throws<ArgumentException>("valueColumn", () => rule.RequireBinomialGrid("group", "cell", "trials"));
        Assert.Throws<ArgumentException>("valueColumn", () => rule.RequireBinomialGrid("group", "group", "trials"));
        Assert.Throws<ArgumentException>("trialsColumn", () => rule.RequireBinomialGrid("group", "age", "cell"));
        Assert.Throws<ArgumentException>("trialsColumn", () => rule.RequireBinomialGrid("group", "age", "group"));
    }

    [Fact]
    public void AGridNeedsDifferentGroupsAndValues()
    {
        Assert.Throws<ArgumentException>("groups", () => BinomialGrid.Create([], [8], 10));
        Assert.Throws<ArgumentException>("groups", () => BinomialGrid.Create(["A", "A"], [8], 10));
        Assert.Throws<ArgumentException>("groups", () => BinomialGrid.Create(["A", ""], [8], 10));
        Assert.Throws<ArgumentException>("values", () => BinomialGrid.Create(["A"], [], 10));
        Assert.Throws<ArgumentException>("values", () => BinomialGrid.Create(["A"], [8, 8], 10));
        Assert.Throws<ArgumentException>("values", () => BinomialGrid.Create(["A"], [0, -0.0], 10));
        Assert.Throws<ArgumentException>("values", () => BinomialGrid.Create(["A"], [double.NaN], 10));
        Assert.Throws<ArgumentOutOfRangeException>("trialsPerCell", () => BinomialGrid.Create(["A"], [8], 0));
        Assert.Equal(["A", "a"], BinomialGrid.Create(["A", "a"], [8], 10).Groups);
    }

    [Fact]
    public void StudyDataKeepsItsRowsWhenTheFrameChanges()
    {
        int[] successes = [2, 3, 4, 3, 5, 7, 4, 6, 8];
        var frame = ReplicationStudy.Frame(ReplicationStudy.Original);
        frame.RemoveAt(3);
        frame.Add(new Series<int>(successes, "successes"));
        var data = StudyData.FromFrame("original", "v1", frame).WithUnit("age", "year");
        successes[0] = 10;
        ((Series<int>)frame[4])[1] = 10;
        ((Series<double>)frame[1])[0] = 99;
        frame.RemoveAt(0);

        var bound = ReplicationStudy.Plan().Bind(data, ReplicationStudy.OriginalRequest);
        Assert.Equal([2, 3, 4, 3, 5, 7, 4, 6, 8], ((BinomialResponse)bound.Specification.Response).Successes.ToArray());
        Assert.Equal(-2, bound.Specification.Design[0, 1]);
        Assert.Equal(9, data.RowCount);
        Assert.Equal("v1", data.Revision);
        Assert.Equal("year", data.Units["age"]);
    }

    [Fact]
    public void StudyDataRefusesAFrameThatNoPlanCanUse()
    {
        var frame = ReplicationStudy.Frame(ReplicationStudy.Original);
        Assert.Throws<ArgumentException>("frame", () => StudyData.FromFrame("s", "v1", new DataFrame()));
        Assert.Throws<ArgumentException>("frame", () => StudyData.FromFrame("s", "v1", DataFrame.Create([Series.Create(Array.Empty<int>(), name: "x")])));
        Assert.Throws<ArgumentException>("studyId", () => StudyData.FromFrame("", "v1", frame));
        Assert.Throws<ArgumentException>("revision", () => StudyData.FromFrame("s", "", frame));
        var data = StudyData.FromFrame("s", "v1", frame);
        Assert.Throws<ArgumentException>("column", () => data.WithUnit("AGE", "year"));
        Assert.Throws<ArgumentException>("unit", () => data.WithUnit("age", " "));
        Assert.Throws<ArgumentException>("column", () => data.WithUnit("age", "year").WithUnit("age", "year"));
        Assert.Empty(data.Units);
    }
}
