// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Regression;

/// <summary>Checks intervals for the means of logistic and Poisson fits, and of predictors from them.</summary>
public sealed class CountIntervalTests
{
    // The R script allows 5e-13 between processors. This was set before the first comparison. It is relative for numbers above 1.
    private const double Tolerance = 1e-11;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("binomial")]
    [InlineData("poisson")]
    public void LimitsMatchPredictGlmAndTheContrastOfEachRow(string name)
    {
        var reference = ModelReference.Linear(name);
        var (fit, frame, offset) = Example(name);
        var level = reference.Number("newRows.level");
        var rows = fit.Schema.Transform(frame);
        var intervals = fit.GetConfidenceIntervals(rows, offset, level);
        Check("mean", interval => interval.Mean);
        Check("lower", interval => interval.Lower);
        Check("upper", interval => interval.Upper);
        Assert.Equal(fit.PredictMean(rows, offset), intervals.Select(interval => interval.Mean));

        for (var i = 0; i < intervals.Length; i++)
        {
            var row = fit.Estimate(Contrast.Linear(fit.Schema, rows.RowSpan(i), "row"))[0];
            var shift = offset is null ? 0 : offset.Values[i];
            Close(reference.Vector("newRows.linearPredictor")[i], row.Estimate + shift);
            Close(reference.Vector("newRows.standardError")[i], row.StandardError);
            var (lower, upper) = row.GetConfidenceInterval(level);
            Close(Mean(lower + shift), intervals[i].Lower);
            Close(Mean(upper + shift), intervals[i].Upper);
        }

        var predicted = fit.ToPredictor().PredictIntervals(frame, level);
        Assert.Equal(intervals.Select(interval => interval.Lower), predicted.Lower.ToArray());
        Assert.Equal(intervals.Select(interval => interval.Upper), predicted.Upper.ToArray());
        var link = fit.ToPredictor().PredictIntervals(frame, level, new PredictionOptions { Scale = PredictionScale.LinearPredictor });
        for (var i = 0; i < intervals.Length; i++)
        {
            Close(reference.Vector("newRows.linearPredictor")[i], link.Means[i]);
            Close(reference.Vector("newRows.standardError")[i], (link.Upper[i] - link.Lower[i]) / (2 * 1.6448536269514722));
        }

        void Check(string field, Func<FittedInterval, double> read)
        {
            var expected = reference.Vector("newRows." + field);
            Assert.Equal(expected.Length, intervals.Length);
            for (var i = 0; i < expected.Length; i++)
            {
                Close(expected[i], read(intervals[i]));
            }
        }

        double Mean(double predictor) => name == "poisson" ? Math.Exp(predictor) : 1 / (1 + Math.Exp(-predictor));

        static void Close(double expected, double actual) =>
            Assert.Equal(expected, actual, Tolerance * Math.Max(1, Math.Abs(expected)));
    }

    [Fact]
    public void TheExampleOfTheDocumentationIsRight()
    {
        // The two log odds are log(1/4) and log 4, each with a variance of 1 / (5 * 0.2 * 0.8) = 1.25. Their average is 0 with a
        // variance of 2.5 / 4.
        var x = Series.Create([-1d, 1], name: "x");
        var fit = GeneralizedLinearModel.FitBinomial(Binomial(Series.Create([1, 4], name: "hits"), 5).On(Intercept + x), Token).GetFitOrThrow();
        ReadOnlyDataFrame next = [ReadOnlySeries.Create([0, double.NaN], name: "x")];
        var intervals = fit.GetConfidenceIntervals(fit.Schema.Transform(next));
        var limit = 1.9599639845400542 * Math.Sqrt(0.625);
        Assert.Equal(0.5, intervals[0].Mean, 1e-12);
        Assert.Equal(1 / (1 + Math.Exp(limit)), intervals[0].Lower, 1e-10);
        Assert.Equal(1 / (1 + Math.Exp(-limit)), intervals[0].Upper, 1e-10);
        Assert.Equal((0.175, 0.825), (Math.Round(intervals[0].Lower, 3), Math.Round(intervals[0].Upper, 3)));
        Assert.Equal((double.NaN, double.NaN, double.NaN), (intervals[1].Mean, intervals[1].Lower, intervals[1].Upper));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(double.NaN)]
    public void ArgumentsAreCheckedByName(double level)
    {
        var (fit, frame, offset) = Example("poisson");
        var rows = fit.Schema.Transform(frame);
        Assert.Throws<ArgumentOutOfRangeException>(nameof(level), () => fit.GetConfidenceIntervals(rows, offset, level));
        Assert.Throws<ArgumentNullException>("rows", () => fit.GetConfidenceIntervals(null!, offset));
        Assert.Throws<ArgumentException>("offset", () => fit.GetConfidenceIntervals(rows));
        Assert.Throws<ArgumentException>("offset", () => fit.GetConfidenceIntervals(rows, Offset.Fixed([0d, 0, 0])));
    }

    [Fact]
    public void AnOffsetMovesTheIntervalAndAMissingOneGivesNaN()
    {
        // The model has only an intercept, so each row has the log odds of the intercept plus its offset, with one error.
        var fit = (CountFit)FitExamples.All["binomial offset"]();
        var intervals = fit.GetConfidenceIntervals(fit.Schema.Transform(3), Offset.Fixed([0, double.NaN, 2]), 0.9);
        var intercept = fit.GetCoefficientTest(0).GetConfidenceInterval(0.9);
        Assert.Equal(intercept.Lower, LogOdds(intervals[0].Lower), 1e-12);
        Assert.Equal(intercept.Upper, LogOdds(intervals[0].Upper), 1e-12);
        Assert.Equal(intercept.Lower + 2, LogOdds(intervals[2].Lower), 1e-12);
        Assert.Equal(intercept.Upper + 2, LogOdds(intervals[2].Upper), 1e-12);
        Assert.Equal((double.NaN, double.NaN, double.NaN), (intervals[1].Mean, intervals[1].Lower, intervals[1].Upper));

        static double LogOdds(double probability) => Math.Log(probability / (1 - probability));
    }

    [Fact]
    public void AStandardErrorBeyondTheRangeOfADoubleStillGivesTheRightLimits()
    {
        // The log odds are 2 log(2) x. Each row has the information 3 (1/3) (2/3) = 2/3, so the slope has the variance
        // 1 / (2 (2/3) / 4) = 3. At x = 1.1e308 the standard error is 1.9e308, which overflows. The lower limit does not.
        const double Value = 1.1e308;
        var x = Series.Create([-0.5, 0.5], name: "x");
        var fit = GeneralizedLinearModel.FitBinomial(Binomial(Series.Create([1, 2], name: "hits"), 3).On(Intercept + x), Token).GetFitOrThrow();
        ReadOnlyDataFrame next = [ReadOnlySeries.Create([Value, -Value], name: "x")];
        var intervals = fit.GetConfidenceIntervals(fit.Schema.Transform(next), level: 0.5);
        Assert.Equal((1, 1, 1), (intervals[0].Mean, intervals[0].Lower, intervals[0].Upper));
        Assert.Equal((0, 0, 0), (intervals[1].Mean, intervals[1].Lower, intervals[1].Upper));

        var predictor = fit.ToPredictor();
        var chances = predictor.PredictIntervals(next, 0.5);
        Assert.Equal([1, 0], chances.Lower);
        Assert.Equal([1, 0], chances.Upper);
        var logOdds = predictor.PredictIntervals(next, 0.5, new PredictionOptions { Scale = PredictionScale.LinearPredictor });
        var nearest = ((2 * Math.Log(2)) - (0.67448975019608171 * Math.Sqrt(3))) * Value;
        Assert.Equal(1, logOdds.Lower[0] / nearest, 1e-8);
        Assert.Equal(1, logOdds.Upper[1] / -nearest, 1e-8);
        Assert.Equal((double.PositiveInfinity, double.NegativeInfinity), (logOdds.Upper[0], logOdds.Lower[1]));
    }

    // The new rows are those of linear_models.R.
    private static (CountFit Fit, ReadOnlyDataFrame NewRows, Offset? Offset) Example(string name)
    {
        if (name == "binomial")
        {
            var age = Series.Create([-2d, 0, 2, -2, 0, 2, -2, 0, 2], name: "age");
            var group = Series.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], name: "group",
                categories: new CategorySet<string>(["A", "B", "C"]));
            var hits = Series.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], name: "hits");
            return (GeneralizedLinearModel.FitBinomial(Binomial(hits, 10).On(Intercept + (age * group)), Token).GetFitOrThrow(),
                [ReadOnlySeries.Create([-3, 0.5, 4], name: "age"), ReadOnlySeries.Create(["C", "A", "B"], name: "group")], null);
        }

        var y = Series.Create([0, 2, 4, 3, 1, 5, 7, 10], name: "y");
        var x = Series.Create([-1d, 0, 1, 2, -1, 0, 1, 2], name: "x");
        var g = Series.Create([0d, 0, 0, 0, 1, 1, 1, 1], name: "g");
        var time = Series.Create([1d, 2, 1, 1, 1, 2, 2, 1], name: "time");
        var hours = ReadOnlySeries.Create([0.5, 1, 4], name: "time");
        return (GeneralizedLinearModel.FitPoisson(Poisson(y).On(Intercept + x + g, offset: Offset.LogExposure(time)), Token).GetFitOrThrow(),
            [ReadOnlySeries.Create([-2, 0.5, 3], name: "x"), ReadOnlySeries.Create([1d, 0, 1], name: "g"), hours], Offset.LogExposure(hours));
    }
}
