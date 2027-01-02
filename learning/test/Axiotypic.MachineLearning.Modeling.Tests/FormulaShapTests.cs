// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Explainability;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.MachineLearning.Modeling;

public sealed class FormulaShapTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The R reference keeps full double precision. A mean preserves the bound on one fitted value.
    // Each contribution averages differences of two means, so allow twice that error.
    private const double MeanTolerance = 5e-13;
    private const double ContributionTolerance = 2 * MeanTolerance;

    private static ReadOnlyDataFrame Training() =>
    [
        ReadOnlySeries.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], name: "age"),
        ReadOnlySeries.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group"),
        ReadOnlySeries.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits"),
    ];

    private static ReadOnlyDataFrame Rows(double[] ages, string[] groups) =>
        [ReadOnlySeries.Create(groups, name: "group"), ReadOnlySeries.Create(ages, name: "age")];

    private static BinomialFit Fit(Coding? coding = null)
    {
        var age = Formula.Continuous<double>("age", Center.Mean);
        var group = Formula.Categorical("group", coding ?? Coding.Treatment("A"), ["A", "B", "C"]);
        var spec = Formula.Binomial("hits", 10).On(Formula.Intercept + age * group).Bind(Training());
        return GeneralizedLinearModel.FitBinomial(spec, tolerance: 1e-13).GetFitOrThrow();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void MissingValuesIdentifyTheOriginalTableAndRow(int batch)
    {
        var fit = Fit();
        var good = Rows([9], ["B"]);
        var missing = Rows([8, 9, 10, double.NaN], ["A", "B", "C", "A"]);
        void Explain(ReadOnlyDataFrame reference, ReadOnlyDataFrame rows) =>
            FormulaShap.Exact(fit, reference, rows, PredictionScale.Probability,
                limits: new ShapLimits { MaxBatchRows = batch }, cancellationToken: Token);

        var referenceError = Assert.Throws<ArgumentException>("reference", () => Explain(missing, good));
        var queryError = Assert.Throws<ArgumentException>("rows", () => Explain(good, missing));
        Assert.Contains("Missing 'age' at row 3.", referenceError.Message, StringComparison.Ordinal);
        Assert.Contains("Missing 'age' at row 3.", queryError.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AgeAndGroupMatchAllFourRMeansUnderEitherCoding(bool sum)
    {
        var cases = ReferenceFile.Load("linear_models.json").GetProperty("cases");
        var binomial = ReferenceFile.Find(cases, "binomial");
        var p = ReferenceFile.Doubles(binomial.GetProperty("fittedValues"));
        var empty = p.Average();
        var age = (p[2] + p[5] + p[8]) / 3;
        var group = (p[3] + p[4] + p[5]) / 3;
        var both = p[5];
        Assert.Equal(46.6667, 100 * empty, 4);
        Assert.Equal(63.2341, 100 * age, 4);
        Assert.Equal(50, 100 * group, 4);
        Assert.Equal(70, 100 * both, 4);

        var fit = Fit(sum ? Coding.Sum() : Coding.Treatment("A"));
        var query = Rows([12], ["B"]);
        var result = FormulaShap.Exact(fit, Training(), query, PredictionScale.Probability,
            limits: new ShapLimits { MaxBatchRows = 2 }, cancellationToken: Token);
        var atTwelve = FormulaShap.Exact(fit, Rows([12, 12, 12], ["A", "B", "C"]), query,
            PredictionScale.Probability, cancellationToken: Token);
        var inB = FormulaShap.Exact(fit, Rows([8, 10, 12], ["B", "B", "B"]), query,
            PredictionScale.Probability, cancellationToken: Token);
        Assert.Equal(empty, result.BaseValues[0], MeanTolerance);
        Assert.Equal(age, atTwelve.BaseValues[0], MeanTolerance);
        Assert.Equal(group, inB.BaseValues[0], MeanTolerance);
        Assert.Equal(both, result.Predictions[0], MeanTolerance);
        Assert.Equal(0, inB.Values[0, 1]);
        Assert.Equal(both - group, inB.Values[0, 0], ContributionTolerance);

        Assert.Equal(["age", "group"], result.InputNames.ToArray());
        var contributions = result.GetValues(0);
        Assert.Equal(((age - empty) + (both - group)) / 2, contributions[0], ContributionTolerance);
        Assert.Equal(((group - empty) + (both - age)) / 2, contributions[1], ContributionTolerance);
        Assert.Equal(18.28, 100 * contributions[0], 2);
        Assert.Equal(5.05, 100 * contributions[1], 2);
        Assert.Equal(PredictionScale.Probability, result.Scale);
        Assert.Equal(ShapMethod.Exact, result.Method);
        Assert.Equal(9, result.ReferenceCount);
        Assert.Equal(28, result.EvaluationCount);
        Assert.Equal(16, result.BatchCount);
    }

    [Fact]
    public void FormulaContributionsPrintAsARanking()
    {
        var result = FormulaShap.Exact(Fit(), Training(), Rows([12, 8], ["B", "A"]), PredictionScale.Probability,
            cancellationToken: Token);
        Assert.Contains("Mean absolute SHAP", result.ToString(), StringComparison.Ordinal);
        Assert.Equal(TextContentWriter.Render(result), result.ToString());
        Assert.Contains("Exact SHAP on the Probability scale for 2 query rows and 9 reference rows.", result.ToString(), StringComparison.Ordinal);
        Assert.Contains("The base value is 0.466667.", result.ToString(), StringComparison.Ordinal);
        var table = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(new ContentOptions { MaxDigits = null }).Blocks));
        Assert.Equal(["age", "group"], table.Rows.Select(row => row[0].ToString()));
        for (var i = 0; i < result.InputNames.Length; i++)
        {
            var mean = (Math.Abs(result.Values[0, i]) + Math.Abs(result.Values[1, i])) / 2;
            Assert.Equal(mean, result.GetMeanAbsoluteContribution(i), ContributionTolerance);
            Assert.Equal(result.GetMeanAbsoluteContribution(i), double.Parse(table.Rows[i][1].ToString(), CultureInfo.InvariantCulture));
        }

        var limited = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(new ContentOptions { MaxRows = 1 }).Blocks));
        Assert.Equal(new OmittedRows(1, 1), limited.OmittedRows);
        Assert.Equal("age", Assert.Single(limited.Rows)[0].ToString());
    }

    [Fact]
    public void OppositeContributionsOfTwoHaveAMeanOfZeroAndAMeanMagnitudeOfTwo()
    {
        ReadOnlyDataFrame training =
        [
            ReadOnlySeries.Create([0d, 1, 0, 1, 2], name: "a"),
            ReadOnlySeries.Create([0d, 0, 1, 1, 3], name: "b"),
            ReadOnlySeries.Create([0d, 4, 4, 0, 1], name: "x"),
            ReadOnlySeries.Create([1d, 6, 6, 3, 7], name: "y"),
        ];
        var terms = Formula.Continuous<double>("a") + Formula.Continuous<double>("b") + Formula.Continuous<double>("x");
        var fit = GeneralizedLinearModel.FitGaussian(Formula.Gaussian("y").On(Formula.Intercept + terms).Bind(training)).GetFitOrThrow();

        // The outcome is 1 + a + b + x. Only x differs between these rows, and its mean is 2.
        ReadOnlyDataFrame rows =
        [
            ReadOnlySeries.Create([1d, 1], name: "a"),
            ReadOnlySeries.Create([1d, 1], name: "b"),
            ReadOnlySeries.Create([0d, 4], name: "x"),
        ];
        var result = FormulaShap.Exact(fit, rows, rows, PredictionScale.Mean, cancellationToken: Token);
        Assert.Equal(["a", "b", "x"], result.InputNames.ToArray());
        Assert.Equal(-2, result.Values[0, 2], 1e-12);
        Assert.Equal(2, result.Values[1, 2], 1e-12);
        Assert.Equal(2, result.GetMeanAbsoluteContribution(2), 1e-12);

        // The other two tie at exactly zero and keep their order.
        Assert.Equal(0, result.GetMeanAbsoluteContribution(0));
        Assert.Equal(0, result.GetMeanAbsoluteContribution(1));
        var table = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(ContentOptions.Default).Blocks));
        Assert.Equal(["x", "a", "b"], table.Rows.Select(row => row[0].ToString()));
        Assert.Throws<ArgumentOutOfRangeException>("input", () => result.GetMeanAbsoluteContribution(-1));
        Assert.Throws<ArgumentOutOfRangeException>("input", () => result.GetMeanAbsoluteContribution(3));
    }

    [Fact]
    public void AFormatterForTheScaleNamesItInTheReport()
    {
        var result = FormulaShap.Exact(Fit(), Training(), Training(), PredictionScale.Probability, cancellationToken: Token);
        var options = new ContentOptions
        {
            Formatters = ContentFormatters.Empty.With<PredictionScale>((_, _) => RichContent.Create(new ParagraphBlock("chance"))),
        };
        Assert.Contains("Exact SHAP on the chance scale for", TextContentWriter.Render(result, options), StringComparison.Ordinal);
    }

    [Fact]
    public void TheLargestContributionComesFirstAndItsNameIsEscapedOnlyByTheWriter()
    {
        const string Name = "big|\n\u202E";
        ReadOnlyDataFrame rows =
        [
            ReadOnlySeries.Create([1d, 2, 3, 4, 5], name: "small"),
            ReadOnlySeries.Create([0d, 1, 1, 0, 1], name: Name),
            ReadOnlySeries.Create([1d, 12, 13, 4, 15], name: "y"),
        ];
        var terms = Formula.Continuous<double>("small") + Formula.Continuous<double>(Name);
        var fit = GeneralizedLinearModel.FitGaussian(Formula.Gaussian("y").On(Formula.Intercept + terms).Bind(rows)).GetFitOrThrow();
        var result = FormulaShap.Exact(fit, rows, rows, PredictionScale.Mean, cancellationToken: Token);
        var table = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(ContentOptions.Default).Blocks));
        Assert.Equal([Name, "small"], table.Rows.Select(row => row[0].ToString()));
        Assert.Contains(@"big|\n\u202E", result.ToString(), StringComparison.Ordinal);
        Assert.Contains(@"big\|\\n\\u202E", MarkdownContentWriter.Render(result), StringComparison.Ordinal);
        Assert.Contains(@"big|\n\u202E", HtmlContentWriter.Render(result), StringComparison.Ordinal);
    }

    [Fact]
    public void TrialCountsApplyToEveryComparisonAndLogOddsUseTheirOwnMean()
    {
        var fit = Fit();
        var reference = Training();
        var queries = Rows([12, 12, 12], ["B", "B", "B"]);
        int[] trials = [1, 25, 0];
        var successes = FormulaShap.Exact(fit, reference, queries, PredictionScale.ExpectedSuccesses, trials: trials, cancellationToken: Token);
        Assert.Contains("The base value varies between queries.", successes.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("The base value is", successes.ToString(), StringComparison.Ordinal);
        var probability = FormulaShap.Exact(fit, reference, queries, PredictionScale.Probability, cancellationToken: Token);
        var logOdds = FormulaShap.Exact(fit, reference, queries, PredictionScale.LinearPredictor, cancellationToken: Token);
        var direct = fit.PredictMean(fit.Schema.Transform(queries));
        var baseline = fit.PredictMean(fit.Schema.Transform(reference)).Average();
        Assert.Equal(66, probability.EvaluationCount);
        Assert.Equal(84, successes.EvaluationCount);
        for (var i = 0; i < trials.Length; i++)
        {
            Assert.Equal(trials[i] * direct[i], successes.Predictions[i], MeanTolerance);
            Assert.Equal(trials[i] * baseline, successes.BaseValues[i], MeanTolerance);
            for (var input = 0; input < 2; input++)
            {
                Assert.Equal(trials[i] * probability.Values[i, input], successes.Values[i, input], ContributionTolerance);
            }
        }

        Assert.Equal(fit.Specification.LinearPredictor(fit.Coefficients).Average(), logOdds.BaseValues[0], MeanTolerance);
        Assert.Equal(Math.Log(direct[0] / (1 - direct[0])), logOdds.Predictions[0], MeanTolerance);
        Assert.Equal(logOdds.Predictions[0], logOdds.BaseValues[0] + logOdds.Values[0, 0] + logOdds.Values[0, 1], MeanTolerance);
    }

    [Fact]
    public void SavedFitCanExplainProbabilitiesWithoutTrainingRows()
    {
        var fit = Fit();
        using var stream = new MemoryStream();
        fit.Save(stream);
        stream.Position = 0;
        var loaded = GeneralizedLinearModel.Load<BinomialFit>(stream);
        var reference = Training();
        var query = Rows([12], ["B"]);
        var result = FormulaShap.Exact(loaded, reference, query, PredictionScale.Probability, cancellationToken: Token);
        var expected = FormulaShap.Exact(fit, reference, query, PredictionScale.Probability, cancellationToken: Token);
        Assert.Equal(expected.BaseValues[0], result.BaseValues[0]);
        Assert.Equal(expected.GetValues(0).ToArray(), result.GetValues(0).ToArray());
        Assert.Throws<InvalidOperationException>(() => FormulaShap.Exact(loaded, reference, query,
            PredictionScale.LinearPredictor, cancellationToken: Token));
    }

    [Fact]
    public void RejectsMismatchedInputsUnknownLevelsAndInvalidScales()
    {
        var fit = Fit();
        var reference = Training();
        var query = Rows([12], ["B"]);
        var unknown = Rows([12], ["D"]);
        var missing = Rows([double.NaN], ["A"]);
        ReadOnlyDataFrame wrongType = [ReadOnlySeries.Create([12], name: "age"), query[0]];
        ReadOnlyDataFrame wrongName = [ReadOnlySeries.Create([12d], name: "Age"), query[0]];
        const PredictionScale probability = PredictionScale.Probability;
        Assert.Throws<ArgumentException>(() => FormulaShap.Exact(fit, reference, unknown,
            probability, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => FormulaShap.Exact(fit, unknown, query,
            probability, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => FormulaShap.Exact(fit, reference, missing,
            probability, cancellationToken: Token));
        Assert.Throws<ArgumentException>("rows", () => FormulaShap.Exact(fit, reference, wrongName,
            probability, cancellationToken: Token));
        Assert.Throws<ArgumentException>("rows", () => FormulaShap.Exact(fit, reference, wrongType,
            probability, cancellationToken: Token));
        Assert.Throws<ArgumentException>("reference", () => FormulaShap.Exact(fit, ReadOnlyDataFrame.Empty, query,
            probability, cancellationToken: Token));
        Assert.Throws<ArgumentException>("reference", () => FormulaShap.Exact(fit, wrongType, query,
            probability, cancellationToken: Token));
        Assert.Throws<ArgumentException>("scale", () => FormulaShap.Exact(fit, reference, query,
            PredictionScale.Mean, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => FormulaShap.Exact(fit, reference, query,
            probability, trials: [5], cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => FormulaShap.Exact(fit, reference, query,
            PredictionScale.ExpectedSuccesses, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => FormulaShap.Exact(fit, reference, query,
            PredictionScale.ExpectedSuccesses, trials: [-1], cancellationToken: Token));
    }

    [Fact]
    public void LimitsCoverEveryQueryIncludingRepeatedBaselines()
    {
        var fit = Fit();
        var reference = Training();
        var queries = Rows([12, 10], ["B", "A"]);
        var limits = new ShapLimits { MaxEvaluations = 55 };
        Assert.Throws<NotSupportedException>(() => FormulaShap.Exact(fit, reference, queries,
            PredictionScale.ExpectedSuccesses, trials: [5, 20], limits: limits, cancellationToken: Token));
        Assert.Throws<NotSupportedException>(() => FormulaShap.Exact(fit, reference, queries,
            PredictionScale.Probability, limits: limits with { MaxBytes = 1 }, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => FormulaShap.Exact(fit, reference, queries,
            PredictionScale.Probability, limits: limits with { MaxBatchRows = 0 }, cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => FormulaShap.Exact(fit, reference, queries,
            PredictionScale.Probability, cancellationToken: new CancellationToken(true)));
    }
}
