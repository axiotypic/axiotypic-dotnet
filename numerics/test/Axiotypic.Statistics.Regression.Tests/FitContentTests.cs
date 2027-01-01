// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Testing;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Regression;

/// <summary>What a fit says about itself. The numbers come from the members of the fit, which other tests check.</summary>
public sealed class FitContentTests
{
    private static readonly string[] s_headings = ["Term", "Estimate", "Std. error", "Statistic", "df", "p-value", "Lower", "Upper"];

    public static TheoryData<string> Fits => [.. FitExamples.All.Keys];

    public static TheoryData<string> MixedFits => [.. MixedFitExamples.All.Keys];

    [Fact]
    public void AGaussianFitShowsTheNumbersOfItsTests()
    {
        var fit = (GaussianFit)FitExamples.All["gaussian"]();
        CheckNumbers(fit, fit.Schema, index =>
        {
            var test = fit.GetCoefficientTest(index);
            var (lower, upper) = test.GetConfidenceInterval(0.95);
            return [fit.Coefficients[index], test.StandardError, test.Statistic, fit.DegreesOfFreedom, test.PValue, lower, upper];
        }, s_headings);
        AssertNotes(fit, "9 rows, ", " residual degrees of freedom.", "95% confidence interval", "t distribution", "Standard errors: usual");
    }

    [Theory]
    [InlineData("binomial")]
    [InlineData("poisson")]
    public void ACountFitShowsTheNumbersOfItsTestsAndSaysThatTheyHaveNoDegreesOfFreedom(string example)
    {
        var fit = (CountFit)FitExamples.All[example]();
        CheckNumbers(fit, fit.Schema, index =>
        {
            var test = fit.GetCoefficientTest(index);
            var (lower, upper) = test.GetConfidenceInterval(0.95);
            return [fit.Coefficients[index], test.StandardError, test.Statistic, test.PValue, lower, upper];
        }, [.. s_headings.Where(heading => heading != "df")]);
        AssertNotes(fit, "9 rows, ", "normal distribution, which has no degrees of freedom", "Standard errors: usual");
    }

    [Theory]
    [InlineData("reml", "restricted maximum likelihood (REML)")]
    [InlineData("ml", "fitted by maximum likelihood")]
    [InlineData("dense", "restricted maximum likelihood (REML)")]
    public void AGaussianMixedFitShowsItsSatterthwaiteTests(string example, string method)
    {
        var fit = MixedFitExamples.All[example]();
        CheckNumbers(fit, fit.Schema, index =>
        {
            var test = fit.GetCoefficientTest(index);
            var (lower, upper) = test.GetConfidenceInterval(0.95);
            return [fit.Coefficients[index], test.StandardError, test.Statistic, test.DegreesOfFreedom, test.PValue, lower, upper];
        }, s_headings);
        CheckDeviations(fit);
        AssertNotes(fit, "60 rows, ", method, "Satterthwaite's method", "Standard errors: usual");
    }

    [Theory]
    [InlineData("binomial", "Laplace")]
    [InlineData("poisson", "Laplace")]
    [InlineData("quadrature", "adaptive quadrature with 9 nodes")]
    public void AMixedFitOfCountsShowsItsErrorsAndSaysThatItHasNoTests(string example, string method)
    {
        var fit = MixedFitExamples.All[example]();
        CheckNumbers(fit, fit.Schema, index => [fit.Coefficients[index], Math.Sqrt(fit.Covariance[index, index])],
            ["Term", "Estimate", "Std. error"]);
        CheckDeviations(fit);
        AssertNotes(fit, method, "no tests or intervals", "Standard errors: from the curvature of the log likelihood, which includes");

        var known = GeneralizedLinearMixedModel.Fit(fit.Specification,
            new MixedFitOptions { Method = fit.Method, CovarianceMethod = MixedCovarianceMethod.KnownVariances },
            TestContext.Current.CancellationToken).GetFitOrThrow();
        AssertNotes(known, "Standard errors: from the formula that takes the estimated variances of the groups as known. They can be too small");
    }

    [Theory]
    [InlineData("HC0")]
    [InlineData("HC1")]
    [InlineData("HC2")]
    [InlineData("HC3")]
    [InlineData("Groups")]
    [InlineData("Equal-weighted cosine")]
    public void EachErrorMethodNamesItselfInTheNotes(string name)
    {
        foreach (var fit in new[] { FitExamples.All["gaussian"](), FitExamples.All["binomial"](), FitExamples.All["poisson"]() })
        {
            var method = name switch
            {
                "Groups" => ErrorMethod.Groups(Series.Create([1, 1, 2, 2, 3, 3, 4, 4, 5], name: "clinic")),
                "Equal-weighted cosine" => ErrorMethod.NearbyPeriods(CosineErrorTests.Months(fit.ObservationCount)),
                _ => ErrorMethod.UnequalVariance(Enum.Parse<LeverageCorrection>(name)),
            };
            var robust = fit.WithErrors(method);
            var hasDegrees = robust.DegreesOfFreedom is not null;
            CheckNumbers(robust, fit.Schema, index =>
            {
                var test = robust.GetCoefficientTest(index);
                var (lower, upper) = test.GetConfidenceInterval(0.95);
                double[] degrees = hasDegrees ? [test.DegreesOfFreedom!.Value] : [];
                return [test.Estimate, test.StandardError, test.Statistic, .. degrees, test.PValue, lower, upper];
            }, [.. s_headings.Where(heading => hasDegrees || heading != "df")]);
            AssertNotes(robust, $"Standard errors: {name}, which", hasDegrees ? "t distribution" : "normal distribution");
        }
    }

    [Fact]
    public void AVerySmallPValueIsNotZero()
    {
        var x = Series.Create([-3d, -1, 0, 2, 5, 1, -2, 4, 3, -4], name: "age");
        var y = Series.Create([-2d, 1, 3, 6, 14, 2, -4, 9, 11, -9], name: "score");
        var fit = GeneralizedLinearModel.FitGaussian(Gaussian(y).On(Intercept + x)).GetFitOrThrow();
        Assert.InRange(fit.GetCoefficientTest(1).PValue, 0, 0.0001);
        Assert.Equal("< 0.0001", Cell(Table(fit), 1, "p-value"));
        Assert.Equal("< 0,0001", Cell(Table(fit, new() { FormatProvider = CultureInfo.GetCultureInfo("de-DE") }), 1, "p-value"));
        Assert.InRange(fit.GetCoefficientTest(0).PValue, 0.0001, 1);
        Assert.StartsWith("0.0", Cell(Table(fit), 0, "p-value"), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Fits))]
    public void AFitFromAFileHasTheSameText(string example)
    {
        var fit = FitExamples.All[example]();
        using var file = new MemoryStream();
        fit.Save(file);
        file.Position = 0;
        var loaded = GeneralizedLinearModel.Load<RegressionFit>(file);
        Assert.False(loaded.HasTrainingRows);
        Assert.Equal(fit.ToString(), loaded.ToString());
        Assert.Equal(TextContentWriter.Render(fit), fit.ToString());
        AssertColumnsAreExplained(fit);
    }

    [Theory]
    [MemberData(nameof(MixedFits))]
    public void AMixedFitFromAFileHasTheSameText(string example)
    {
        var fit = MixedFitExamples.All[example]();
        using var file = new MemoryStream();
        fit.Save(file);
        file.Position = 0;
        var loaded = GeneralizedLinearMixedModel.Load(file);
        Assert.False(loaded.HasTrainingRows);

        // A binomial fit needs its rows to give the warning about separation, so the text of a loaded one says that it cannot.
        const string Note = "This fit is from a file, so it cannot show whether the data set an upper limit on the variation between the groups.\n";
        Assert.Equal(example is "binomial" or "quadrature", loaded.ToString().Contains(Note, StringComparison.Ordinal));

        // Only this example is a Laplace fit with one or two deviations in each row, so only it has the other note.
        const string LaplaceNote = "This fit is from a file, so it cannot show whether the Laplace approximation overestimated how much the groups vary.\n";
        Assert.Equal(example == "poisson", loaded.ToString().Contains(LaplaceNote, StringComparison.Ordinal));
        Assert.Equal(fit.ToString(), loaded.ToString().Replace(Note, "", StringComparison.Ordinal).Replace(LaplaceNote, "", StringComparison.Ordinal));
        Assert.Equal(TextContentWriter.Render(fit), fit.ToString());
        AssertColumnsAreExplained(fit);
        Assert.Equal(fit.IsSingular, Warnings(fit).Any(text => text.StartsWith("The fit is singular.", StringComparison.Ordinal)));
    }

    [Fact]
    public void ASingularFitNamesTheGroupsAndKeepsTheErrors()
    {
        var fit = MixedFitExamples.All["singular"]();
        var warning = Assert.Single(Warnings(fit));
        Assert.Contains("'group'", warning, StringComparison.Ordinal);
        Assert.Contains("no tests or intervals", warning, StringComparison.Ordinal);
        Assert.Contains("Use KenwardRoger", warning, StringComparison.Ordinal);
        Assert.Equal(["Term", "Estimate", "Std. error"], Headings(Table(fit)));
    }

    [Fact]
    public void AFitThatSeparatesTheAnswersHasAWarning()
    {
        // In the first fit, each person gives the same answer to both questions. In the second, one person does not.
        Assert.StartsWith("The coefficients and the group deviations separate the yes answers from the no answers.",
            Assert.Single(Warnings(Fit([1, 1, 1, 1, 0, 0, 0, 0]))), StringComparison.Ordinal);
        Assert.Empty(Warnings(Fit([1, 1, 1, 1, 0, 0, 0, 1])));

        static MixedModelFit Fit(int[] answers)
        {
            var ones = new DesignMatrixBuilder(8).Intercept().Build();
            var person = GroupIndex.Create(Series.Create([1, 1, 2, 2, 3, 3, 4, 4], name: "person"), [1, 2, 3, 4]);
            return GeneralizedLinearMixedModel.Fit(new RegressionSpec(ones, Response.Binomial(answers, 1), Link.Logit)
                .WithVarying(person, ones)).GetFitOrThrow();
        }
    }

    [Fact]
    public void AFitWithoutResidualDegreesOfFreedomShowsItsEstimatesAndTheReason()
    {
        var fit = FitExamples.All["saturated"]();
        Assert.Equal(["Term", "Estimate"], Headings(Table(fit)));
        Assert.Equal("There are no standard errors, tests or intervals. Variance-based inference requires residual degrees of freedom.",
            Assert.Single(Warnings(fit)));
        AssertNotes(fit, "2 rows, 0 residual degrees of freedom.");
        Assert.DoesNotContain("Standard errors:", fit.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ATestThatTheMethodRefusesLeavesAGapWithAReason()
    {
        // One group alone was treated, so its rows cannot show how much treated groups vary.
        var design = new DesignMatrixBuilder().Continuous("treated", [1d, 1, 0, 0, 0, 0, 0, 0])
            .Continuous("other", [0d, 0, 1, 1, 1, 1, 1, 1]).Build();
        var fit = GeneralizedLinearModel.FitGaussian(
            new RegressionSpec(design, Response.Gaussian([4d, 6, 1, 2, 3, 5, 2, 2]), Link.Identity)).GetFitOrThrow();
        var robust = fit.WithErrors(ErrorMethod.Groups(Series.Create([1, 1, 2, 2, 3, 3, 4, 4], name: "clinic")));
        var table = Table(robust);
        Assert.Equal(s_headings, Headings(table));
        Assert.Equal("5", Cell(table, 0, "Estimate"));
        Assert.All(s_headings[2..], heading => Assert.Equal("", Cell(table, 0, heading)));
        Assert.All(s_headings, heading => Assert.NotEqual("", Cell(table, 1, heading)));
        var warning = Assert.Single(Warnings(robust));
        Assert.StartsWith("There are no standard errors, tests or intervals for 'treated'. The Groups error of", warning, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Gaussian")]
    [InlineData("binomial")]
    [InlineData("Poisson")]
    public void AnEstimableFitShowsTheNumbersOfItsEstimatesAndNoOtherCoefficient(string family)
    {
        var fit = GeneralizedLinearModel.FitEstimable(Study(family, "A", "B")).GetFitOrThrow();
        var schema = fit.Specification.Design.Schema;

        // The intercept and A have no single value either, although only B is in the list.
        Assert.Equal(["B"], fit.DesignRank.AliasedColumns.Select(column => column.DisplayName));
        Assert.Equal("The design has 4 columns and rank 3.", FirstLine(fit));
        string[] headings = [.. s_headings.Where(heading => family == "Gaussian" || heading != "df")];
        foreach (var options in new[] { ContentOptions.Default, new() { MaxDigits = null } })
        {
            var table = Table(fit, options);
            Assert.Equal(headings, Headings(table));
            Assert.Equal(["Intercept", "A", "B", "age"], table.Rows.Select(row => Text(row[0])));
            foreach (var row in table.Rows[..3])
            {
                Assert.Equal("not estimable", Text(row[1]));
                Assert.All(row[2..], cell => Assert.Equal("", Text(cell)));
            }
        }

        var test = fit.Estimate(Contrast.ForColumn(schema.Columns[3]))[0];
        var (lower, upper) = test.GetConfidenceInterval(0.95);
        double[] degrees = test.DegreesOfFreedom is { } count ? [count] : [];
        double[] expected = [test.Estimate, test.StandardError, test.Statistic, .. degrees, test.PValue, lower, upper];
        var (exact, rounded) = (Table(fit, new() { MaxDigits = null }).Rows[3], Table(fit).Rows[3]);
        for (var i = 0; i < expected.Length; i++)
        {
            Check(expected[i], Text(exact[i + 1]), Text(rounded[i + 1]), headings[i + 1] == "p-value");
        }

        AssertNotes(fit, "6 rows, 3 residual degrees of freedom.", "95% confidence interval", "Standard errors: usual",
            "Not estimable means that the data do not give the coefficient a single value.",
            family == "Gaussian" ? "t distribution with 3 degrees" : "normal distribution");
        Assert.Contains($"a {family} fit", Text(Table(fit).Title!), StringComparison.Ordinal);
        Assert.Empty(Warnings(fit));

        // The ordinary fit without B has the columns that this fit keeps. Only its coefficient of age has a meaning here.
        var kept = GeneralizedLinearModel.Fit(Study(family, "A"), TestContext.Current.CancellationToken).GetFitOrThrow();
        Assert.Equal(Text(Table(kept).Rows[2][1]), Text(rounded[1]));
        Assert.All(Table(kept).Rows[..2], row => Assert.DoesNotContain(Text(row[1]), fit.ToString(), StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Fits))]
    public void AnEstimableFitWithEveryColumnHasTheTextOfTheOrdinaryFitAfterItsRank(string example)
    {
        var ordinary = FitExamples.All[example]();
        var fit = GeneralizedLinearModel.FitEstimable(ordinary.Specification).GetFitOrThrow();
        var count = ordinary.Schema.ColumnCount;
        Assert.Equal($"The design has {count} {(count == 1 ? "column" : "columns")} and rank {count}.", FirstLine(fit));
        Assert.DoesNotContain("ot estimable", fit.ToString(), StringComparison.Ordinal);
        if (Headings(Table(ordinary)).Contains("Statistic"))
        {
            Assert.Equal(Headings(Table(ordinary)), Headings(Table(fit)));

            // Below the normal range, Estimate divides numbers that have lost digits. The ordinary test divides before that.
            if (example != "slope below the normal range")
            {
                Assert.Equal($"{FirstLine(fit)}\n\n{ordinary}", fit.ToString());
            }

            return;
        }

        // The ordinary fit still shows its coefficients here. This one refuses to estimate anything.
        Assert.Equal(["Term", "Estimate"], Headings(Table(fit)));
        Assert.All(Table(fit).Rows, row => Assert.Equal("estimable", Text(row[1])));
        Assert.Equal(Assert.Single(Warnings(ordinary)).Replace("no standard errors", "no estimates, standard errors", StringComparison.Ordinal),
            Assert.Single(Warnings(fit)));
    }

    [Fact]
    public void AnEstimableFitWithoutResidualDegreesOfFreedomSaysWhichColumnsAreEstimable()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("A", [1d, 1, 0]).Continuous("B", [0d, 0, 1])
            .Continuous("age", [30d, 40, 35]).Build();
        var fit = GeneralizedLinearModel.FitEstimable(new(design, Response.Gaussian([12d, 23, 20]), Link.Identity)).GetFitOrThrow();
        Assert.Equal(0, fit.DegreesOfFreedom);
        Assert.Throws<InvalidOperationException>(() => fit.Estimate(Contrast.ForColumn(design.Schema.Columns[3])));
        Assert.Equal(["Term", "Estimate"], Headings(Table(fit)));
        Assert.Equal(["not estimable", "not estimable", "not estimable", "estimable"], Table(fit).Rows.Select(row => Text(row[1])));
        Assert.Equal("There are no estimates, standard errors, tests or intervals. Variance-based inference requires residual degrees of freedom.",
            Assert.Single(Warnings(fit)));
        AssertNotes(fit, "3 rows, 0 residual degrees of freedom.");
        Assert.DoesNotContain("Standard errors:", fit.ToString(), StringComparison.Ordinal);

        // No coefficient of this design is estimable, but B - A is. The warning says why Estimate refuses that too.
        var groups = new DesignMatrixBuilder().Intercept().Continuous("A", [1d, 0]).Continuous("B", [0d, 1]).Build();
        var none = GeneralizedLinearModel.FitEstimable(new(groups, Response.Gaussian([1d, 2]), Link.Identity)).GetFitOrThrow();
        var gap = Contrast.Linear(groups.Schema, [0, -1, 1], "B - A");
        Assert.True(none.DesignRank.IsEstimable(gap));
        Assert.Equal("Variance-based inference requires residual degrees of freedom.",
            Assert.Throws<InvalidOperationException>(() => none.Estimate(gap)).Message);
        Assert.All(Table(none).Rows, row => Assert.Equal("not estimable", Text(row[1])));
        Assert.Equal(Assert.Single(Warnings(fit)), Assert.Single(Warnings(none)));
    }

    [Fact]
    public void TheContentOfAnEstimableFitDoesNotNeedAContrastForEachAliasedColumn()
    {
        // The rank is 2, whatever the number of columns. A contrast for each column would take four times the memory for twice
        // the columns.
        var (few, many) = (Allocated(1000), Allocated(2000));
        Assert.InRange(many, few, 3 * few);

        static long Allocated(int columns)
        {
            var builder = new DesignMatrixBuilder().Intercept().Continuous("1", [0d, 0, 0, 1, 1, 1]);
            for (var column = 2; column < columns; column++)
            {
                builder.Continuous(column.ToString(CultureInfo.InvariantCulture), new double[6]);
            }

            var fit = GeneralizedLinearModel.FitEstimable(new(builder.Build(), Response.Gaussian([1d, 2, 3, 5, 6, 8]), Link.Identity)).GetFitOrThrow();
            Assert.Equal(2, fit.DesignRank.Rank);
            return AllocationCounter.Allocated(() => fit.ToContent(ContentOptions.Default));
        }
    }

    [Fact]
    public void AnEstimateOutOfRangeLeavesAGapInAnEstimableFitWithAReason()
    {
        // The response is 1e10 times the age, and the age is in units that make its slope about 1e310.
        const string Name = "a|b\n\u202Ec";
        double[] age = [30, 40, 50, 35, 45, 60];
        var design = new DesignMatrixBuilder().Intercept().Continuous("zero", new double[6])
            .Continuous(Name, [.. age.Select(value => value * 1e-300)]).Continuous("z", [0d, 1, 0, 1, 1, 0]).Build();
        var fit = GeneralizedLinearModel.FitEstimable(new(design,
            Response.Gaussian([.. age.Select((value, i) => (value + Math.Sin(i)) * 1e10)]), Link.Identity)).GetFitOrThrow();
        Assert.Throws<OverflowException>(() => fit.Estimate(Contrast.ForColumn(design.Schema.Columns[2])));
        var table = Table(fit);
        Assert.Equal(("not estimable", "estimable"), (Cell(table, 1, "Estimate"), Cell(table, 2, "Estimate")));
        Assert.All(s_headings[2..], heading => Assert.Equal("", Cell(table, 2, heading)));
        Assert.All(s_headings, heading => Assert.NotEqual("", Cell(table, 0, heading)));
        Assert.All(s_headings, heading => Assert.NotEqual("", Cell(table, 3, heading)));
        Assert.Equal($"There are no estimates, standard errors, tests or intervals for '{Name}'. Contrast estimate overflowed.",
            Assert.Single(Warnings(fit)));

        // The name is in the warning and in the table. Each writer escapes it once.
        AssertCount(2, @"a|b\n\u202Ec", fit.ToString());
        AssertCount(2, @"a\|b\\n\\u202Ec", MarkdownContentWriter.Render(fit));
        AssertCount(2, @"a|b\n\u202Ec", HtmlContentWriter.Render(fit));

        static void AssertCount(int expected, string part, string text) =>
            Assert.Equal(expected, text.Split(part).Length - 1);
    }

    [Fact]
    public void ANarrowTerminalDoesNotSplitAnEstimateBesideWords()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("A", [1d, 1, 1, 0, 0, 0]).Continuous("B", [0d, 0, 0, 1, 1, 1])
            .Continuous("age", [30e6, 40e6, 50e6, 35e6, 45e6, 60e6]).Build();
        var fit = GeneralizedLinearModel.FitEstimable(
            new(design, Response.Gaussian([12d, 23, 36, 20, 30, 49]), Link.Identity)).GetFitOrThrow();
        var estimate = Cell(Table(fit), 3, "Estimate");
        Assert.EndsWith("E-06", estimate, StringComparison.Ordinal);
        for (var width = 20; width <= 120; width++)
        {
            using var output = new StringWriter { NewLine = "\n" };
            using (var writer = new ConsoleContentWriter(output) { Terminal = new TerminalSettings { Width = width } })
            {
                writer.Write(fit);
            }

            // A terminal that is too narrow leaves out the column. It never shows a part of the number.
            var shown = output.ToString().Split([' ', '\n']).Where(word => word.StartsWith(estimate[..5], StringComparison.Ordinal));
            Assert.All(shown, word => Assert.Equal(estimate, word));
            Assert.True(width < 60 || shown.Any(), $"The estimate is missing at width {width}.");
        }
    }

    [Fact]
    public void ATerminalOf80ColumnsShowsLongTermsAndWholeNumbers()
    {
        const string Term = "Household income before tax in the year of the first visit";
        double[] x = [.. Enumerable.Range(0, 40).Select(i => 1000d * ((i * 7 % 40) + 1))];
        var design = new DesignMatrixBuilder().Intercept().Continuous(Term, x).Build();
        var fit = GeneralizedLinearModel.FitGaussian(new RegressionSpec(design,
            Response.Gaussian([.. x.Select((value, i) => 5 - (0.00123457 * value) + Math.Sin(i))]), Link.Identity)).GetFitOrThrow();
        using var output = new StringWriter { NewLine = "\n" };
        using (var writer = new ConsoleContentWriter(output) { Terminal = new TerminalSettings { Width = 79 } })
        {
            writer.Write(fit);
        }

        var lines = output.ToString().Split('\n');
        Assert.All(lines, line => Assert.InRange(line.Length, 0, 79));
        var table = Table(fit);
        foreach (var heading in new[] { "Estimate", "Std. error", "Lower", "Upper" })
        {
            Assert.Contains(lines, line => line.Split(' ').Contains(Cell(table, 1, heading)));
        }

        Assert.All(Term.Split(' '), word => Assert.Contains(word, output.ToString(), StringComparison.Ordinal));
        Assert.Contains("columns do", output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Compares each cell with the number, first with every digit and then with the six that the table shows.</summary>
    private static void CheckNumbers(IContentSource fit, DesignSchema schema, Func<int, double[]> numbers, string[] headings)
    {
        var exact = Table(fit, new() { MaxDigits = null });
        var rounded = Table(fit);
        Assert.Equal(headings, Headings(exact));
        Assert.Equal(headings, Headings(rounded));
        Assert.Equal(schema.ColumnCount, exact.Rows.Length);
        for (var row = 0; row < exact.Rows.Length; row++)
        {
            Assert.Equal(schema.Columns[row].DisplayName, Text(exact.Rows[row][0]));
            var expected = numbers(row);
            Assert.Equal(headings.Length - 1, expected.Length);
            for (var i = 0; i < expected.Length; i++)
            {
                Check(expected[i], Text(exact.Rows[row][i + 1]), Text(rounded.Rows[row][i + 1]), headings[i + 1] == "p-value");
            }
        }
    }

    private static void CheckDeviations(MixedModelFit fit)
    {
        double[] expected = [.. fit.Varying.SelectMany(block =>
            Enumerable.Range(0, block.Schema.ColumnCount).Select(i => Math.Sqrt(block.Covariance[i, i])))];
        var exact = fit.ToContent(new() { MaxDigits = null }).Blocks.OfType<TableBlock>().ElementAt(1);
        var rounded = fit.ToContent(ContentOptions.Default).Blocks.OfType<TableBlock>().ElementAt(1);
        Assert.Equal(expected.Length, exact.Rows.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Check(expected[i], Text(exact.Rows[i][2]), Text(rounded.Rows[i][2]), isPValue: false);
        }
    }

    private static void Check(double expected, string exact, string rounded, bool isPValue)
    {
        if (isPValue && expected < 0.0001)
        {
            Assert.Equal(("< 0.0001", "< 0.0001"), (exact, rounded));
            return;
        }

        Assert.Equal(expected, double.Parse(exact, CultureInfo.InvariantCulture));
        // Six digits leave an error of at most half of the last one, which is 5e-6 of the number if the first digit is 1.
        Assert.InRange(Math.Abs(double.Parse(rounded, CultureInfo.InvariantCulture) - expected), 0, 5.0001e-6 * Math.Abs(expected));
    }

    /// <summary>Checks that a table with fewer columns than usual says why.</summary>
    private static void AssertColumnsAreExplained(IContentSource fit)
    {
        var headings = Headings(Table(fit));
        var text = TextContentWriter.Render(fit);
        if (!headings.Contains("Statistic"))
        {
            Assert.Contains("tests or intervals", text, StringComparison.Ordinal);
        }
        else if (!headings.Contains("df"))
        {
            Assert.Contains("no degrees of freedom", text, StringComparison.Ordinal);
        }
    }

    private static void AssertNotes(IContentSource fit, params string[] parts)
    {
        var notes = string.Join('\n', Table(fit).Notes.Select(Text));
        Assert.All(parts, part => Assert.Contains(part, notes, StringComparison.Ordinal));
    }

    /// <summary>A model of two groups and an age, with a column for each group that is named.</summary>
    private static RegressionSpec Study(string family, params string[] groups)
    {
        var builder = new DesignMatrixBuilder().Intercept();
        foreach (var group in groups)
        {
            builder.Continuous<double>(group, group == "A" ? [1, 1, 1, 0, 0, 0] : [0, 0, 0, 1, 1, 1]);
        }

        var design = builder.Continuous("age", [30d, 40, 50, 35, 45, 60]).Build();
        return family switch
        {
            "Gaussian" => new(design, Response.Gaussian([12d, 23, 36, 20, 30, 49]), Link.Identity),
            "binomial" => new(design, Response.Binomial([1, 3, 6, 2, 5, 8], 10), Link.Logit),
            _ => new(design, Response.Poisson([1, 3, 4, 2, 4, 9]), Link.Log),
        };
    }

    private static string FirstLine(EstimableFit fit) =>
        Text(Assert.Single(Assert.IsType<ParagraphBlock>(fit.ToContent(ContentOptions.Default).Blocks[0]).Lines));

    private static TableBlock Table(IContentSource fit, ContentOptions? options = null) =>
        fit.ToContent(options ?? ContentOptions.Default).Blocks.OfType<TableBlock>().First();

    private static string[] Warnings(IContentSource fit) =>
        [.. fit.ToContent(ContentOptions.Default).Blocks.OfType<CalloutBlock>().Select(callout => Text(callout.Text))];

    private static string[] Headings(TableBlock table) => [.. table.Columns.Select(column => Text(column.Text))];

    private static string Cell(TableBlock table, int row, string heading) => Text(table.Rows[row][Array.IndexOf(Headings(table), heading)]);

    private static string Text(RichText text) => string.Concat(text.Runs.Select(run => run.Text));
}
