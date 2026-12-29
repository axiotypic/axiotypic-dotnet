// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed class FitResultTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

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
