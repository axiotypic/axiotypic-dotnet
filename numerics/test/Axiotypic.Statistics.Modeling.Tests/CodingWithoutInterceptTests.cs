// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling.Formulas;

namespace Axiotypic.Statistics.Modeling;

/// <summary>A model with no intercept needs a chosen coding for each category, however the caller builds it.</summary>
public sealed class CodingWithoutInterceptTests
{
    private static readonly Series<double> s_y = Series.Create([10d, 11, 12, 13, 14, 15], name: "y");
    private static readonly Series<double> s_x = Series.Create([1d, 2, 4, 3, 5, 7], name: "x");
    private static readonly Series<string> s_g = Series.Create(["A", "A", "B", "B", "C", "C"], name: "g",
        categories: new CategorySet<string>(["A", "B", "C"]));
    private static readonly Series<string> s_h = Series.Create(["X", "Y", "X", "Y", "X", "Y"], name: "h",
        categories: new CategorySet<string>(["X", "Y"]));

    private const string Builder = "builder";
    private const string NamedFormula = "named formula";
    private const string DirectFormula = "series formula";

    public static TheoryData<string> Ways => [Builder, NamedFormula, DirectFormula];

    [Theory]
    [MemberData(nameof(Ways))]
    public void OneCategoryIsNamedAndEachListedChangeWorks(string way)
    {
        AssertError(way, new Model(["g"]),
            "The model has no intercept, and no coding was chosen for the category 'g'. Add Intercept. " +
            "Or use Coding.Indicators() for 'g' to give each of its levels a column. " +
            "Or choose another coding for 'g': Coding.Treatment(reference), which holds the reference level at zero, " +
            "or Coding.Sum(), which makes the level effects add to zero.");

        Assert.Equal([1, 0, 0], Row(way, new Model(["g"], Intercept: true)));
        Assert.Equal([1, 0, 0], Row(way, new Model(["g"], G: Coding.Indicators())));
        Assert.Equal([0, 1], Row(way, new Model(["g"], G: Coding.Treatment("C")), row: 2));
        Assert.Equal([-1, -1], Row(way, new Model(["g"], G: Coding.Sum()), row: 4));

        // The first level is the default reference. It is a choice when the caller names it.
        Assert.Equal([0, 0], Row(way, new Model(["g"], G: Coding.Treatment("A"))));
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public void ACategoryInAnInteractionIsNotToldToUseIndicators(string way)
    {
        foreach (var terms in new string[][] { ["x", "g", "g:x"], ["x:g", "x", "g"] })
        {
            AssertError(way, new Model(terms),
                "The model has no intercept, and no coding was chosen for the category 'g'. Add Intercept. " +
                "Or choose a coding for 'g': Coding.Treatment(reference), which holds the reference level at zero, " +
                "or Coding.Sum(), which makes the level effects add to zero.");

            Assert.Equal(6, Build(way, new Model(terms, Intercept: true)).Design.ColumnCount);
            Assert.Equal(5, Build(way, new Model(terms, G: Coding.Treatment("B"))).Design.ColumnCount);
            Assert.Equal(5, Build(way, new Model(terms, G: Coding.Sum())).Design.ColumnCount);
        }
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public void TwoCategoriesAreBothNamedAndIndicatorsForEitherIsEnough(string way)
    {
        AssertError(way, new Model(["h", "x", "g"]),
            "The model has no intercept, and no coding was chosen for the categories 'h' and 'g'. Add Intercept. " +
            "Or use Coding.Indicators() for 'h' or 'g' to give each of its levels a column. " +
            "Or choose another coding for each of 'h' and 'g': Coding.Treatment(reference), which holds the reference " +
            "level at zero, or Coding.Sum(), which makes the level effects add to zero.");

        Assert.Equal(5, Build(way, new Model(["h", "x", "g"], Intercept: true)).Design.ColumnCount);
        Assert.Equal(5, Build(way, new Model(["h", "x", "g"], G: Coding.Indicators())).Design.ColumnCount);
        Assert.Equal(5, Build(way, new Model(["h", "x", "g"], H: Coding.Indicators())).Design.ColumnCount);
        Assert.Equal(4, Build(way, new Model(["h", "x", "g"], Coding.Treatment("A"), Coding.Treatment("X"))).Design.ColumnCount);
        Assert.Equal(4, Build(way, new Model(["h", "x", "g"], Coding.Sum(), Coding.Sum())).Design.ColumnCount);
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public void OnlyCategoriesWithNoChosenCodingAreNamed(string way)
    {
        var error = Error(way, new Model(["g", "h"], G: Coding.Sum()));
        Assert.Contains("the category 'h'.", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("'g'", error.Message, StringComparison.Ordinal);
        Assert.Equal(4, Build(way, new Model(["g", "h"], G: Coding.Sum(), H: Coding.Indicators())).Design.ColumnCount);
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public void IndicatorsAreOfferedOnlyForTheCategoryOutsideTheInteraction(string way)
    {
        string[] terms = ["x", "g", "h", "x:g"];
        var error = Error(way, new Model(terms));
        Assert.Contains("the categories 'g' and 'h'.", error.Message, StringComparison.Ordinal);
        Assert.Contains("Coding.Indicators() for 'h' to", error.Message, StringComparison.Ordinal);
        Assert.Equal(7, Build(way, new Model(terms, H: Coding.Indicators())).Design.ColumnCount);
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public void ACrossOfTwoCategoriesIsReported(string way)
    {
        var error = Error(way, new Model(["g", "h", "g:h"]));
        Assert.Contains("the categories 'g' and 'h'.", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Indicators", error.Message, StringComparison.Ordinal);
        Assert.Equal(5, Build(way, new Model(["g", "h", "g:h"], Coding.Sum(), Coding.Treatment("Y"))).Design.ColumnCount);
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public void ContinuousPredictorsNeedNoIntercept(string way) => Assert.Equal([1], Row(way, new Model(["x"])));

    [Fact]
    public void TheBuilderWaitsForBuildAndCanBeCorrectedAfterTheError()
    {
        var builder = new DesignMatrixBuilder().Categorical(s_g);
        Assert.Throws<InvalidOperationException>(builder.Build);
        Assert.Equal([1, 0, 0], builder.Intercept().Build().RowSpan(0).ToArray());

        builder = new DesignMatrixBuilder().Categorical(s_g);
        Assert.Throws<InvalidOperationException>(builder.Build);
        Assert.Equal(4, builder.Categorical(s_h, Coding.Indicators()).Build().ColumnCount);
    }

    [Fact]
    public void ANamedFormulaFailsBeforeItReadsAFrame()
    {
        var g = Formula.Categorical<string>("g");
        Assert.Throws<ArgumentException>("terms", () => Formula.Gaussian("y").On(g));
        Assert.Throws<ArgumentException>("terms", () => Formula.Poisson("y").On(g));
        Assert.Throws<ArgumentException>("terms", () => Formula.Bernoulli("y").On(g));
    }

    [Fact]
    public void ASingleCategoricalSeriesIsReportedForEachResponse()
    {
        var counts = Series.Create([0, 1, 1, 0, 1, 0], name: "n");
        Assert.Throws<ArgumentException>("terms", () => SeriesFormula.Gaussian(s_y).On(s_g));
        Assert.Throws<ArgumentException>("terms", () => SeriesFormula.Poisson(counts).On(s_g));
        Assert.Throws<ArgumentException>("terms", () => SeriesFormula.Bernoulli(counts).On(s_g));
    }

    [Fact]
    public void TooFewKnownLevelsAreReportedInsteadOfTheCoding()
    {
        // No listed change except full indicators works for one level, and none works for a series with no levels.
        var one = Series.Create(["A", "A", "A", "A", "A", "A"], name: "g", categories: new CategorySet<string>(["A"]));
        var none = Series.Create(["A", "A", "B", "B", "C", "C"], name: "g");
        var named = Formula.Gaussian("y").On(Formula.Categorical<string>("g", levels: ["A"]));
        var direct = SeriesFormula.Gaussian(s_y);
        DataFrame frame = [s_y, one];

        AssertLevels("requires more levels", () => new DesignMatrixBuilder().Categorical(one));
        AssertLevels("requires more levels", () => direct.On(one));
        AssertLevels("requires more levels", () => direct.On(SeriesFormula.Continuous(s_x) * SeriesFormula.Categorical(one)));
        AssertLevels("requires more levels", () => direct.On(SeriesFormula.Categorical(none, levels: ["A"])));
        AssertLevels("requires more levels", () => named.Bind(frame));
        AssertLevels("Supply explicit levels", () => new DesignMatrixBuilder().Categorical(none));
        AssertLevels("Supply explicit levels", () => direct.On(SeriesFormula.Categorical(none)));

        // One level is valid with full indicators, and explicit levels bring back the error about the coding.
        Assert.Equal(1, direct.On(SeriesFormula.Categorical(one, Coding.Indicators())).Design.ColumnCount);
        Assert.Throws<ArgumentException>("terms", () => direct.On(SeriesFormula.Categorical(none, levels: ["A", "B", "C"])));

        static void AssertLevels(string text, Func<object> build) =>
            Assert.Contains(text, Assert.Throws<ArgumentException>("levels", build).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALevelErrorComesBeforeAMissingCodingOfAnotherCategory(bool last)
    {
        var one = Series.Create(["A", "A", "A", "A", "A", "A"], name: "g", categories: new CategorySet<string>(["A"]));
        DataFrame frame = [s_y, one, s_h];
        foreach (var coding in new Coding?[] { null, Coding.Treatment("A"), Coding.Sum() })
        {
            AssertLevels(() => Named(coding, null));
            AssertLevels(() => Direct(coding, null));
            AssertLevels(() => last ? new DesignMatrixBuilder().Categorical(s_h).Categorical(one, coding).Build()
                : new DesignMatrixBuilder().Categorical(one, coding).Categorical(s_h).Build());

            // A change to the other category cannot help.
            AssertLevels(() => Named(coding, Coding.Indicators()));
            AssertLevels(() => Direct(coding, Coding.Indicators()));
        }

        Assert.Equal(2, Named(Coding.Indicators(), null).Design.ColumnCount);
        Assert.Equal(2, Direct(Coding.Indicators(), null).Design.ColumnCount);

        RegressionSpec Named(Coding? g, Coding? h)
        {
            var first = Formula.Categorical<string>("g", g, ["A"]);
            var second = Formula.Categorical<string>("h", h, ["X", "Y"]);
            return Formula.Gaussian("y").On(last ? second + first : first + second).Bind(frame);
        }

        RegressionSpec Direct(Coding? g, Coding? h)
        {
            var first = SeriesFormula.Categorical(one, g);
            var second = SeriesFormula.Categorical(s_h, h);
            return SeriesFormula.Gaussian(s_y).On(last ? second + first : first + second);
        }

        static void AssertLevels(Func<object> build) => Assert.Contains("'g' requires more levels",
            Assert.Throws<ArgumentException>("levels", build).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AVaryingInterceptIsNotAnInterceptOfTheModel()
    {
        var response = Formula.Gaussian("y");
        var varying = Formula.Varying(Formula.Intercept, Formula.Group<string>("h"));
        const string Start = "The model has no intercept outside Varying, and no coding was chosen for the category 'g'. " +
            "Add Intercept outside Varying. Or use Coding.Indicators() for 'g'";
        var error = Assert.Throws<ArgumentException>("terms", () => response.On(Formula.Categorical<string>("g") + varying));
        Assert.StartsWith(Start, error.Message, StringComparison.Ordinal);
        error = Assert.Throws<ArgumentException>("terms", () => SeriesFormula.Gaussian(s_y).On(
            SeriesFormula.Categorical(s_g) + SeriesFormula.Varying(SeriesFormula.Intercept, s_h)));
        Assert.StartsWith(Start, error.Message, StringComparison.Ordinal);

        // A slope that varies by group is not an intercept, so the message does not mention Varying.
        var slope = Formula.Varying(Formula.Continuous<double>("x"), Formula.Group<string>("h"));
        error = Assert.Throws<ArgumentException>("terms", () => response.On(Formula.Categorical<string>("g") + slope));
        Assert.StartsWith("The model has no intercept, and", error.Message, StringComparison.Ordinal);

        DataFrame frame = [s_y, s_g, s_h];
        var spec = response.On(Formula.Intercept + Formula.Categorical<string>("g") + varying).Bind(frame);
        Assert.Equal(3, spec.Design.ColumnCount);
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public void RemovingTheInterceptAndReloadingTheSchemaStillWork(string way)
    {
        var full = Build(way, new Model(["x", "g", "x:g"], Intercept: true));
        var reduced = full.Without(full.Design.Schema.Terms[0]);
        Assert.Equal(TermKind.Continuous, reduced.Design.Schema.Terms[0].Kind);
        Assert.Equal([1, 2, 3, 4, 5], reduced.FullColumnIndices);

        using var stream = new MemoryStream();
        reduced.Design.Schema.Save(stream);
        stream.Position = 0;
        var loaded = DesignSchema.Load(stream);
        DataFrame frame = [s_x, s_g];
        var rows = loaded.Transform(frame);
        for (var row = 0; row < s_x.Length; row++)
        {
            Assert.Equal(full.Design.RowSpan(row)[1..].ToArray(), reduced.Design.RowSpan(row).ToArray());
            Assert.Equal(full.Design.RowSpan(row)[1..].ToArray(), rows.RowSpan(row).ToArray());
        }
    }

    private static double[] Row(string way, Model model, int row = 0) => Build(way, model).Design.RowSpan(row).ToArray();

    private static Exception Error(string way, Model model) => way == Builder
        ? Assert.Throws<InvalidOperationException>(() => Build(way, model))
        : Assert.Throws<ArgumentException>("terms", () => Build(way, model));

    private static void AssertError(string way, Model model, string message) =>
        Assert.Equal(way == Builder ? message : message + " (Parameter 'terms')", Error(way, model).Message);

    // A term is a predictor, or two predictors joined by a colon for their product.
    private static RegressionSpec Build(string way, Model model)
    {
        switch (way)
        {
            case Builder:
                var builder = new DesignMatrixBuilder();
                foreach (var name in model.Terms.Where(term => !term.Contains(':', StringComparison.Ordinal)))
                {
                    _ = name == "x" ? builder.Continuous(s_x)
                        : name == "g" ? builder.Categorical(s_g, model.G) : builder.Categorical(s_h, model.H);
                }

                foreach (var pair in model.Terms.Where(term => term.Contains(':', StringComparison.Ordinal)))
                {
                    builder.Interaction(pair.Split(':')[0], pair.Split(':')[1]);
                }

                var design = (model.Intercept ? builder.Intercept() : builder).Build();
                return new RegressionSpec(design, Response.Gaussian(s_y), Link.Identity);

            case NamedFormula:
                MainEffect Named(string name) => name == "x" ? Formula.Continuous<double>("x")
                    : Formula.Categorical<string>(name, name == "g" ? model.G : model.H);
                var named = model.Terms.Select(term => term.Split(':') is [var left, var right]
                    ? Formula.Interaction(Named(left), Named(right)) : Named(term)).Aggregate(Formula.Include);
                DataFrame frame = [s_y, s_x, s_g, s_h];
                return Formula.Gaussian("y").On(model.Intercept ? named + Formula.Intercept : named).Bind(frame);

            default:
                SeriesEffect Direct(string name) => name == "x" ? SeriesFormula.Continuous(s_x)
                    : name == "g" ? SeriesFormula.Categorical(s_g, model.G) : SeriesFormula.Categorical(s_h, model.H);
                var direct = model.Terms.Select(term => term.Split(':') is [var left, var right]
                    ? SeriesFormula.Interaction(Direct(left), Direct(right)) : Direct(term)).Aggregate(SeriesFormula.Include);
                return SeriesFormula.Gaussian(s_y).On(model.Intercept ? direct + SeriesFormula.Intercept : direct);
        }
    }

    private sealed record Model(string[] Terms, Coding? G = null, Coding? H = null, bool Intercept = false);
}
