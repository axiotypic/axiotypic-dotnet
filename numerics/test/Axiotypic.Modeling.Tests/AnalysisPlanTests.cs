// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics;
using static Axiotypic.Modeling.StudyExample;

namespace Axiotypic.Modeling;

public sealed class AnalysisPlanTests
{
    // Log odds of B minus A at age 12, with age centered at 10: the group B coefficient plus twice the slope difference.
    private static readonly double[] s_weights = [0, 0, 1, 0, 2, 0];

    [Fact]
    public void BothStudiesGiveTheQuantityTheSameWeightsThroughTheirOwnSchemas()
    {
        var plan = Plan();
        var original = plan.Bind(Study(Original), OriginalRequest);
        var replication = plan.Bind(Study(Replication), ReplicationRequest);
        foreach (var bound in new[] { original, replication })
        {
            var quantity = bound.Resolve(Effect);
            Assert.Same(bound.Specification.Design.Schema, quantity.Contrast.Schema);
            Assert.Equal(s_weights, quantity.Contrast.RowSpan(0));
            Assert.Equal(["Intercept", "age", "group[B]", "group[C]", "age:group[B]", "age:group[C]"],
                bound.Specification.Design.Schema.Columns.Select(column => column.DisplayName));
            Assert.Equal(6, bound.Rank);
            Assert.Empty(bound.Issues);
        }

        Assert.NotSame(original.Specification.Design.Schema, replication.Specification.Design.Schema);
        Assert.Equal([2, 3, 4, 3, 5, 7, 4, 6, 8], Assert.IsType<BinomialResponse>(original.Specification.Response).Successes);
        Assert.Equal([9, 13, 16, 11, 14, 17, 6, 9, 12], Assert.IsType<BinomialResponse>(replication.Specification.Response).Successes);
        Assert.Throws<ArgumentException>(() => original.Resolve("A-B-at-12"));
    }

    [Fact]
    public void ReversingTheProfilesChangesTheSignOfEveryWeight()
    {
        var plan = Plan(Estimand.LogOddsRatio("A-B-at-12", At(12, "A"), At(12, "B")));
        var weights = plan.Bind(Study(Original), OriginalRequest).Resolve("A-B-at-12").Contrast.RowSpan(0);
        Assert.Equal([0, 0, -1, 0, -2, 0], weights);
    }

    // With variance one for each coefficient, the variance is 1 + (12 - center) squared. The mean ages are 10 and 12.
    [Fact]
    public void ALearnedCenterShowsHowThePriorOnTheQuantityChanges()
    {
        Assert.Equal((5, 5), (Variance(Center.At(10), false), Variance(Center.At(10), true)));
        Assert.Equal((5, 1), (Variance(Center.Mean, false), Variance(Center.Mean, true)));

        static double Variance(Center center, bool replication) => Plan(center: center)
            .Bind(Study(replication ? Replication : Original), replication ? ReplicationRequest : OriginalRequest)
            .Resolve(Effect).UnitPriorVariance;
    }

    [Fact]
    public void TheDescriptionKeepsEveryPartOfTheFormulaAndItsTermsNameTheSameTermsInEachStudy()
    {
        var plan = Plan();
        var formula = plan.Description;
        Assert.Equal(1, formula.Version);
        Assert.Equal(("successes", typeof(int), "trials", typeof(int)),
            (formula.Successes, formula.SuccessesType, formula.Trials, formula.TrialsType));
        var age = formula.Predictors[0];
        Assert.Equal(("age", typeof(double), Center.At(10), default(Scale)), (age.Name, age.ItemType, age.Center, age.Scale));
        Assert.True(age.IsNumeric);
        var group = formula.Predictors[1];
        Assert.Equal(("group", typeof(string), CodingKind.Treatment, "A"),
            (group.Name, group.ItemType, group.Coding!.Value, group.Reference));
        Assert.Equal(["A", "B", "C"], group.Levels);
        Assert.Equal([default, new("age"), new("group"), new("age", "group")], formula.Terms);

        foreach (var bound in new[] { plan.Bind(Study(Original), OriginalRequest), plan.Bind(Study(Replication), ReplicationRequest) })
        {
            var schema = bound.Specification.Design.Schema;
            Assert.Equal(schema.Terms, formula.Terms.Select(term => term.Resolve(schema)));
        }
    }

    // A label cannot tell a column called "age:group" from the product of age and group.
    [Fact]
    public void AnInputWithTheLabelOfAProductIsAnotherTerm()
    {
        var age = Formula.Continuous<double>("age", Center.At(10));
        var group = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B"]);
        var formula = Formula.Binomial("successes", "trials")
            .On(Formula.Intercept + (age * group) + Formula.Continuous<double>("age:group"));
        var terms = FormulaDescription.Create(formula).Terms;
        DataFrame frame =
        [
            Series.Create([8d, 10, 12, 8], name: "age"), Series.Create(["A", "B", "A", "B"], name: "group"),
            Series.Create([1d, 2, 3, 5], name: "age:group"), Series.Create([1, 2, 3, 4], name: "successes"),
            Series.Create([9, 9, 9, 9], name: "trials"),
        ];
        var schema = formula.Bind(frame).Design.Schema;
        Assert.Equal(TermKind.Continuous, terms.Single(term => term.Left == "age:group").Resolve(schema).Kind);
        Assert.Equal(TermKind.Interaction, terms.Single(term => term.Right == "group").Resolve(schema).Kind);
    }

    [Fact]
    public void ThePlanAndTheStudyKeepTheirOwnCopies()
    {
        string[] levels = ["A", "B", "C"];
        string[] groups = ["A", "B", "C"];
        double[] ages = [8, 10, 12];
        var plan = AnalysisPlan.Create("copies", Formula(levels: levels)).WithUnit("age", "year").WithSample(Rule).WithEstimand(Difference);
        var grid = BinomialGrid.Create(groups, ages, 10);
        var values = Original.Select(cell => cell.Age).ToArray();
        var age = Series.Create(values, name: "age");
        DataFrame frame = [.. Frame(Original).Where(series => series.Name != "age"), age];
        var study = StudyData.FromFrame("study", "v1", frame).WithUnit("age", "year");

        levels[1] = groups[1] = "Z";
        ages[0] = age[0] = values[1] = 99;
        frame.Clear();
        Assert.Equal(9, study.RowCount);
        Assert.Equal(["A", "B", "C"], grid.Groups);
        Assert.Equal([8, 10, 12], grid.Ages);
        var bound = plan.Bind(study, RunRequest.Original(1).WithExpectedGrid(grid));
        Assert.Equal([-2, 0, 2, -2, 0, 2, -2, 0, 2], Enumerable.Range(0, 9).Select(row => bound.Specification.Design[row, 1]));
        Assert.Equal(s_weights, bound.Resolve(Effect).Contrast.RowSpan(0));
    }

    [Fact]
    public void EachStepReturnsACopyOfThePlan()
    {
        var plan = AnalysisPlan.Create("steps", Formula());
        var complete = plan.WithUnit("age", "year").WithSample(Rule).WithEstimand(Difference);
        Assert.Null(plan.Sample);
        Assert.Empty(plan.Estimands);
        Assert.Same(complete.Sample, complete.WithEstimand(Estimand.LogOddsRatio("other", At(12, "C"), At(12, "A"))).Sample);
        Assert.Single(complete.Estimands);

        var quantity = Difference;
        Assert.True(quantity.AllowExtrapolation().AllowsExtrapolation);
        Assert.False(quantity.AllowsExtrapolation);
        Assert.False(SampleRule.RequireComplete("cell").RequiresGrid);
        Assert.True(Rule.RequiresGrid);
    }

    public static TheoryData<string, RegressionFormula> UnsupportedFormulas
    {
        get
        {
            var age = Modeling.Formula.Continuous<double>("age");
            var group = Modeling.Formula.Categorical("group", levels: ["A", "B"]);
            var counts = Modeling.Formula.Binomial("successes", "trials");
            var line = Modeling.Formula.Intercept + age;
            return new()
            {
                { "response", Modeling.Formula.Gaussian("score").On(line) },
                { "response", Modeling.Formula.Poisson("events").On(line) },
                { "column of trials", Modeling.Formula.Binomial("successes", 10).On(line) },
                { "column of trials", Modeling.Formula.Bernoulli("success").On(line) },
                { "offset", counts.On(line, offset: Modeling.Formula.FixedOffset("known")) },
                { "vary by group", counts.On(line + Modeling.Formula.Varying(Modeling.Formula.Intercept, Modeling.Formula.Group("school", ["a", "b"]))) },
                { "no predictors", counts.On(Modeling.Formula.Intercept) },
                { "levels of 'group'", counts.On(Modeling.Formula.Intercept + Modeling.Formula.Categorical<string>("group")) },
                { "Int128", counts.On(Modeling.Formula.Intercept + Modeling.Formula.Continuous<Int128>("age") + group) },
                { "Double", counts.On(Modeling.Formula.Intercept + Modeling.Formula.Categorical("dose", levels: [0.5, 1])) },
                { "Int128", Modeling.Formula.Binomial<Int128, int>("successes", "trials").On(line) },
            };
        }
    }

    [Theory]
    [MemberData(nameof(UnsupportedFormulas), DisableDiscoveryEnumeration = true)]
    public void ThePlanRefusesAFormulaThatItCannotDescribeInFull(string part, RegressionFormula formula)
    {
        var error = Assert.Throws<NotSupportedException>(() => AnalysisPlan.Create("plan", formula));
        Assert.Contains(part, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("A", "A", "B", "A")]
    [InlineData("A", "A", "B", null)]
    [InlineData("A", "A")]
    [InlineData("Z", "A", "B")]
    public void ThePlanRefusesLevelsThatCannotGiveTheCoding(string reference, params string?[] levels)
    {
        var group = Modeling.Formula.Categorical<string>("group", Coding.Treatment(reference), levels!);
        var formula = Modeling.Formula.Binomial("successes", "trials").On(Modeling.Formula.Intercept + group);
        Assert.Equal("formula", Assert.Throws<ArgumentException>(() => AnalysisPlan.Create("plan", formula)).ParamName);
    }

    [Fact]
    public void ThePlanRefusesNamesThatItsFormulaDoesNotHave()
    {
        var plan = AnalysisPlan.Create("plan", Formula());
        Assert.Throws<ArgumentException>(() => AnalysisPlan.Create(" ", Formula()));
        Assert.Throws<ArgumentException>(() => plan.WithUnit("group", "year"));
        Assert.Throws<ArgumentException>(() => plan.WithUnit("Age", "year"));
        Assert.Throws<ArgumentException>(() => plan.WithUnit("age", ""));
        Assert.Throws<ArgumentException>(() => plan.WithUnit("age", "year").WithUnit("age", "year"));

        Assert.Throws<ArgumentException>(() => plan.WithSample(SampleRule.RequireComplete("trials")));
        Assert.Throws<ArgumentException>(() => plan.WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("age", "group", "trials")));
        Assert.Throws<ArgumentException>(() => plan.WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "years", "trials")));
        Assert.Throws<ArgumentException>(() => plan.WithSample(SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "age", "successes")));
        Assert.Throws<InvalidOperationException>(() => plan.WithSample(Rule).WithSample(Rule));
        Assert.Throws<ArgumentException>(() => SampleRule.RequireComplete("cell").RequireBinomialGrid("group", "cell", "trials"));
    }

    [Fact]
    public void ThePlanRefusesProfilesThatDoNotMatchItsPredictors()
    {
        var plan = AnalysisPlan.Create("plan", Formula());
        var group = Profile.Empty.With("group", "A");
        Refuse(group, "no value for 'age'");
        Refuse(At(12, "A").With("site", "north"), "no predictor 'site'");
        Refuse(group.With("age", 12), "float64");
        Refuse(At(12, "Z"), "a level of 'group'");
        Assert.Throws<ArgumentException>(() => plan.WithEstimand(Difference).WithEstimand(Difference));

        void Refuse(Profile profile, string reason)
        {
            var quantity = Estimand.LogOddsRatio("q", At(12, "B"), profile);
            Assert.Contains(reason, Assert.Throws<ArgumentException>(() => plan.WithEstimand(quantity)).Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AProfileRefusesAValueThatNoStudyCouldHave()
    {
        Assert.Throws<ArgumentException>(() => Profile.Empty.With("age", 12d).With("age", 14d));
        Assert.Throws<ArgumentException>(() => Profile.Empty.With("age", double.NaN));
        Assert.Throws<ArgumentException>(() => Profile.Empty.With("age", double.PositiveInfinity));
        Assert.Throws<ArgumentException>(() => Profile.Empty.With("age", NaInt<int>.Na));
        Assert.Throws<ArgumentException>(() => Profile.Empty.With(" ", 12d));
        Assert.Throws<NotSupportedException>(() => Profile.Empty.With("day", DateOnly.MinValue));

        // The same values in another order are the same profile, and a difference would be zero.
        var other = Profile.Empty.With("group", "B").With("age", 12d);
        Assert.Throws<ArgumentException>(() => Estimand.LogOddsRatio("q", At(12, "B"), other));
    }

    [Fact]
    public void AGridRefusesValuesThatDoNotDefineEachPairOnce()
    {
        Assert.Throws<ArgumentException>(() => BinomialGrid.Create([], [8], 10));
        Assert.Throws<ArgumentException>(() => BinomialGrid.Create(["A"], [], 10));
        Assert.Throws<ArgumentException>(() => BinomialGrid.Create(["A", "A"], [8], 10));
        Assert.Throws<ArgumentException>(() => BinomialGrid.Create(["A", ""], [8], 10));
        Assert.Throws<ArgumentException>(() => BinomialGrid.Create(["A"], [0.0, -0.0], 10));
        Assert.Throws<ArgumentException>(() => BinomialGrid.Create(["A"], [double.NaN], 10));
        Assert.False(double.IsNegative(BinomialGrid.Create(["A"], [-0.0], 10).Ages[0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => BinomialGrid.Create(["A"], [8], 0));
        Assert.Throws<InvalidOperationException>(() => OriginalRequest.WithExpectedGrid(BinomialGrid.Create(["A"], [8], 10)));
    }

    [Fact]
    public void ADescriptionDoesNotDependOnTheCulture()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.Equal("q: (age = 12.5, group = B) minus (age = 12, group = A)",
                Estimand.LogOddsRatio("q", At(12.5, "B"), At(12, "A")).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Fact]
    public void ModelingDoesNotReferenceALibraryThatFitsModels()
    {
        var names = typeof(AnalysisPlan).Assembly.GetReferencedAssemblies().Select(name => name.Name);
        Assert.DoesNotContain("Axiotypic.Numerics.Regression", names);
        Assert.DoesNotContain("Axiotypic.Bayesian", names);
    }
}
