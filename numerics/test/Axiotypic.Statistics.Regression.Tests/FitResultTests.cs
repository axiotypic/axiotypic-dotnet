// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed class FitResultTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private sealed class DeclinesEveryValue : IFormatProvider, ICustomFormatter
    {
        public object? GetFormat(Type? formatType) => formatType == typeof(ICustomFormatter) ? this : null;

        public string Format(string? format, object? arg, IFormatProvider? formatProvider) => null!;
    }

    private sealed class Unprintable
    {
        public override string ToString() => throw new InvalidOperationException("private message");
    }

    [Fact]
    public void ACallersFitCannotMakeToStringThrow()
    {
        FitResult<Unprintable> result = new Unprintable();
        Assert.Equal("The result could not be displayed.\n", result.ToString());
        Assert.Throws<InvalidOperationException>(() => result.ToContent(ContentOptions.Default));
    }

    [Fact]
    public void AResultUsesTheContentAndFormattersOfItsFit()
    {
        var result = GeneralizedLinearModel.FitGaussian(Gaussian([1, 4, 4]));
        var fit = result.GetFitOrThrow();
        Assert.Equal(fit.ToString(), result.ToString());
        var summary = RichContent.Create(new ParagraphBlock("Short summary"));
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty.With<GaussianFit>((_, _) => summary),
        };
        Assert.Same(summary, options.GetContent(result));
        Assert.Same(options.GetContent(fit), options.GetContent(result));
    }

    [Fact]
    public void AFailureOrEmptyResultGivesOneWarning()
    {
        Check(new MissingData([new("x", 2), new("y", 3)]), "Missing input values: 2.");
        Check(new RankDeficient(), "linearly dependent");
        Check(new Separated(3), "no finite maximum. Iterations: 3.");
        Check(new NotConverged(1234), "did not converge. Iterations: 1234.");
        Check(default, "The result is empty.");

        static void Check(FitResult<GaussianFit> result, string expected)
        {
            var warning = Assert.IsType<CalloutBlock>(Assert.Single(ContentOptions.Default.GetContent(result).Blocks));
            Assert.Equal(CalloutKind.Warning, warning.Kind);
            Assert.Contains(expected, result.ToString(), StringComparison.Ordinal);
            Assert.Equal(TextContentWriter.Render(result), result.ToString());
        }
    }

    /// <summary>A custom formatter that gives null leaves a number as it is. <c>string.Create</c> would leave it out.</summary>
    [Fact]
    public void AFailureKeepsItsNumberWithACustomFormatterInTheProvider()
    {
        var options = new ContentOptions { FormatProvider = new DeclinesEveryValue() };
        FitResult<GaussianFit>[] failures = [new MissingData([new("x", 2), new("y", 3)]), new Separated(3), new NotConverged(1234)];

        Assert.All(failures, failure => Assert.Equal(TextContentWriter.Render(failure), TextContentWriter.Render(failure, options)));
    }

    [Fact]
    public void AnEstimableFitPrintsItsContentAloneAndInAResult()
    {
        var result = GeneralizedLinearModel.FitEstimable(Gaussian([1, 4, 4]));
        Assert.StartsWith("The design has 2 columns and rank 2.\n", result.ToString(), StringComparison.Ordinal);
        Assert.Equal(result.ToString(), result.GetFitOrThrow().ToString());
        Assert.Equal(MarkdownContentWriter.Render(result), MarkdownContentWriter.Render(result.GetFitOrThrow()));
    }

    [Fact]
    public void ARecordedFitPrintsItsResultAndNotItsRecord()
    {
        const string Name = "a|b\n\u202Ec";
        double[] x = [-2, -1, 0, 1, 2];
        var spec = Binomial(x, [1, 2, 4, 3, 5]);
        var run = GeneralizedLinearModel.FitBinomial(spec, new CountFitOptions(), Token);
        Same(run, Assert.IsType<BinomialFit>(run.Result.Value).ToString());
        Assert.Contains(@"a|b\n\u202Ec", run.ToString(), StringComparison.Ordinal);
        Assert.Contains(@"a\|b\\n\\u202Ec", MarkdownContentWriter.Render(run), StringComparison.Ordinal);
        Assert.Contains(@"a|b\n\u202Ec", HtmlContentWriter.Render(run), StringComparison.Ordinal);

        Same(GeneralizedLinearModel.FitBinomial(Binomial([-2, double.NaN, 0, 1, 2], [1, 2, 4, 3, 5]), new CountFitOptions(), Token),
            "Missing input values: 1.");
        Same(GeneralizedLinearModel.FitBinomial(Binomial([1, 1, 1, 1, 1], [1, 2, 4, 3, 5]), new CountFitOptions(), Token),
            "The columns are linearly dependent");
        Same(GeneralizedLinearModel.FitBinomial(Binomial(x, [0, 0, 0, 6, 6]), new CountFitOptions(), Token), "no finite maximum");
        Same(GeneralizedLinearModel.FitBinomial(spec, new CountFitOptions { MaxIterations = 1, Tolerance = 1e-12 }, Token),
            "did not converge. Iterations: 1.");
        var mixed = GeneralizedLinearMixedModel.Fit(MixedFitExamples.Balanced().Specification, new MixedFitOptions(), Token);
        Same(mixed, mixed.GetFitOrThrow().ToString());

        // A formatter for the fit, or for the result, also applies to a recorded fit.
        var summary = RichContent.Create(new ParagraphBlock("Short summary"));
        Assert.Same(summary, run.ToContent(new() { Formatters = ContentFormatters.Empty.With<BinomialFit>((_, _) => summary) }));
        Assert.Same(summary, run.ToContent(new() { Formatters = ContentFormatters.Empty.With<FitResult<BinomialFit>>((_, _) => summary) }));
        Assert.Throws<ArgumentNullException>("options", () => run.ToContent(null!));

        static RegressionSpec Binomial(double[] x, int[] successes) => new(
            new DesignMatrixBuilder().Intercept().Continuous(Name, x).Build(), Response.Binomial(successes, 6), Link.Logit);

        static void Same<TFit>(RecordedFit<TFit> run, string part) where TFit : class
        {
            Assert.Contains(part, run.ToString(), StringComparison.Ordinal);
            Assert.Equal(run.Result.ToString(), run.ToString());
            Assert.Equal(TextContentWriter.Render(run), run.ToString());
            Assert.Equal(MarkdownContentWriter.Render(run.Result), MarkdownContentWriter.Render(run));
            Assert.Equal(HtmlContentWriter.Render(run.Result), HtmlContentWriter.Render(run));
        }
    }

    [Fact]
    public void TheWriterEscapesTheWholeAliasedNameOnce()
    {
        var name = new string('a', 250) + "x|y\n\u202Ez";
        var design = new DesignMatrixBuilder().Continuous(name, [1d, 2, 3]).Build();
        FitResult<GaussianFit> result = new RankDeficient { AliasedColumn = design.Schema.Columns[0] };
        var warning = Assert.IsType<CalloutBlock>(Assert.Single(ContentOptions.Default.GetContent(result).Blocks));
        Assert.Equal(CalloutKind.Warning, warning.Kind);
        Assert.Contains(name, string.Concat(warning.Text.Runs.Select(run => run.Text)), StringComparison.Ordinal);
        Assert.Contains(@"x|y\n\u202Ez", result.ToString(), StringComparison.Ordinal);
        Assert.Contains(@"x\|y\\n\\u202Ez", MarkdownContentWriter.Render(result), StringComparison.Ordinal);
        Assert.Contains(@"x|y\n\u202Ez", HtmlContentWriter.Render(result), StringComparison.Ordinal);
    }

    [Fact]
    public void GetFitOrThrowReturnsTheFitOrGivesTheReason()
    {
        var fit = GeneralizedLinearModel.FitGaussian(Gaussian([1, 4, 4])).GetFitOrThrow();
        Assert.Same(fit, new FitResult<GaussianFit>(fit).GetFitOrThrow());
        Assert.Contains("Missing input values: 1.", Reason(new MissingData([new MissingObservation("x", 2)])), StringComparison.Ordinal);
        Assert.Contains("linearly dependent", Reason(new RankDeficient()), StringComparison.Ordinal);
        Assert.Contains("no finite maximum. Iterations: 3.", Reason(new Separated(3)), StringComparison.Ordinal);
        Assert.Contains("did not converge. Iterations: 1234.", Reason(new NotConverged(1234)), StringComparison.Ordinal);
        Assert.Contains("empty", Reason(default), StringComparison.Ordinal);

        static string Reason(FitResult<GaussianFit> result) =>
            Assert.Throws<InvalidOperationException>(result.GetFitOrThrow).Message;
    }

    [Fact]
    public void ResultsAreEqualWhenTheirCasesAreEqual()
    {
        FitResult<GaussianFit> separated = new Separated(3);
        Assert.True(separated == new FitResult<GaussianFit>(new Separated(3)));
        Assert.Equal(separated.GetHashCode(), new FitResult<GaussianFit>(new Separated(3)).GetHashCode());
        Assert.True(separated != new FitResult<GaussianFit>(new NotConverged(3)));
        Assert.False(separated.Equals((object?)null));
        Assert.True(default(FitResult<GaussianFit>) == default);

        // Two fits of the same data are separate objects.
        var spec = Gaussian([1, 4, 4]);
        var fit = GeneralizedLinearModel.FitGaussian(spec);
        Assert.True(fit == new FitResult<GaussianFit>(fit.GetFitOrThrow()));
        Assert.True(fit != GeneralizedLinearModel.FitGaussian(spec));
    }

    [Fact]
    public void FitReturnsTheTypeForItsResponse()
    {
        var design = Gaussian([1, 4, 4]).Design;
        Assert.IsType<GaussianFit>(GeneralizedLinearModel.Fit(Gaussian([1, 4, 4]), Token).Value);
        Assert.IsType<BinomialFit>(
            GeneralizedLinearModel.Fit(new(design, Response.Binomial([1, 2, 3], 4), Link.Logit), Token).Value);
        Assert.IsType<PoissonFit>(
            GeneralizedLinearModel.Fit(new(design, Response.Poisson([1, 2, 3]), Link.Log), Token).Value);
    }

    [Fact]
    public void ASwitchOverEachKindOfFitNeedsNoOtherArm()
    {
        var design = Gaussian([1, 4, 4]).Design;
        Assert.Equal("Gaussian", Describe(GeneralizedLinearModel.Fit(Gaussian([1, 4, 4]), Token)));
        Assert.Equal("binomial", Describe(
            GeneralizedLinearModel.Fit(new(design, Response.Binomial([1, 2, 3], 4), Link.Logit), Token)));
        Assert.Equal("Poisson", Describe(
            GeneralizedLinearModel.Fit(new(design, Response.Poisson([1, 2, 3]), Link.Log), Token)));
        Assert.Equal("separated", Describe(new Separated(3)));

        // The build fails if the compiler finds one of these switches incomplete.
        static string Describe(FitResult<RegressionFit> result) => result switch
        {
            GaussianFit => "Gaussian",
            BinomialFit => "binomial",
            PoissonFit => "Poisson",
            MissingData => "missing",
            RankDeficient => "rank deficient",
            Separated => "separated",
            NotConverged => "not converged",
            null => "empty",
        };

        static bool HasTrials(CountFit fit) => fit switch { BinomialFit => true, PoissonFit => false };
        Assert.False(HasTrials(GeneralizedLinearModel.FitPoisson(new(design, Response.Poisson([1, 2, 3]), Link.Log)).GetFitOrThrow()));
    }

    [Fact]
    public void AMixedModelReturnsTheFailureOfItsStartingFit()
    {
        var design = new DesignMatrixBuilder(4).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Bernoulli([1, 1, 1, 1]), Link.Logit);
        var groups = GroupIndex.Create(Series.Create([1, 1, 2, 2], name: "school"), [1, 2]);
        var start = Assert.IsType<Separated>(GeneralizedLinearModel.Fit(spec, Token).Value);
        Assert.True(start.Iterations > 0);
        Assert.Equal(start, GeneralizedLinearMixedModel.Fit(spec.WithVarying(groups, design)).Value);
    }

    private static RegressionSpec Gaussian(double[] y) => new(
        new DesignMatrixBuilder().Intercept().Continuous<double>("x", [-1, 0, 1]).Build(), Response.Gaussian(y), Link.Identity);
}
