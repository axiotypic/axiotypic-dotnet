// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

public sealed class FrameLogisticTests
{
    private static readonly ColumnRef<double> Hours = Col.Named<double>("hours");
    private static readonly ColumnRef<string> Site = Col.Named<string>("site");
    private static readonly ColumnRef<double> Outcome = Col.Named<double>("outcome");
    private static readonly ColumnRef<string> Id = Col.Named<string>("id");
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static FeaturePlan FeaturesForVisits(string? unknownLevel = null) =>
        Features.Combine(Hours.ImputeMean().Standardize(), Site.Trim().Treatment("A", unknownLevel: unknownLevel));

    private static ReadOnlyDataFrame Visits(double extreme = 1000) =>
    [
        ReadOnlySeries.Create([0d, 2, double.NaN, 2, extreme], "hours"),
        ReadOnlySeries.Create(["A", "B", "A", "B", "C"], "site"),
        ReadOnlySeries.Create([0d, 1, 1, 0, 1], "outcome"),
        ReadOnlySeries.Create(["a", "b", "c", "d", "e"], "id"),
    ];

    [Fact]
    public void AllThreeOutputsMatchAnIndependentEncodingAndFit()
    {
        var train = Visits().SliceRows(0, 4);
        var features = FeaturesForVisits();
        var classifier = Classifiers.Logistic(1);
        var plan = features.Then(classifier);
        Assert.Same(features, plan.Features);
        Assert.Same(classifier, plan.Classifier);
        var fit = plan.Fit(train, Outcome, splitKey: Id, cancellationToken: Token);
        var numeric = Assert.IsType<FittedNumericFeature>(fit.Encoder.Features[0]);
        Assert.Equal(4d / 3, numeric.FillValue, 1e-14);

        var matrix = features.Fit(train).Transform(train);
        var separate = classifier.FitSpan(matrix.AsTensorSpan(), [0, 1, 1, 0], cancellationToken: Token);
        var expected = new double[4];
        var predictors = train.SelectColumns(Site, Hours);
        var destination = new double[4];

        separate.PredictLogOddsInto(matrix.AsTensorSpan(), expected);
        Assert.Equal(expected, fit.PredictLogOdds(train));
        Assert.Equal(expected, fit.PredictLogOdds(predictors));
        fit.PredictLogOddsInto(predictors, destination);
        Assert.Equal(expected, destination);

        separate.PredictProbabilitiesInto(matrix.AsTensorSpan(), expected);
        Assert.Equal(expected, fit.PredictProbabilities(train));
        Assert.Equal(expected, fit.PredictProbabilities(predictors));
        fit.PredictProbabilitiesInto(predictors, destination);
        Assert.Equal(expected, destination);

        separate.PredictLabelsInto(matrix.AsTensorSpan(), expected);
        Assert.Equal(expected, fit.PredictLabels(train));
        Assert.Equal(expected, fit.PredictLabels(predictors));
        fit.PredictLabelsInto(predictors, destination);
        Assert.Equal(expected, destination);

        var error = Assert.Throws<ArgumentException>(() => fit.PredictLabels(train.SelectColumns(Site)));
        Assert.Contains("hours", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnseenSiteRequiresAReservedLevel()
    {
        var train = Visits().SliceRows(0, 4);
        ReadOnlyDataFrame query =
        [
            ReadOnlySeries.Create(["C"], "site"),
            ReadOnlySeries.Create([double.NaN], "hours"),
        ];
        var classifier = Classifiers.Logistic(1);
        var strict = FeaturesForVisits().Then(classifier).Fit(train, Outcome, cancellationToken: Token);
        var error = Assert.Throws<ArgumentException>(() => strict.PredictProbabilities(query));
        Assert.Contains("site", error.Message, StringComparison.Ordinal);

        var fit = FeaturesForVisits("Other").Then(classifier).Fit(train, Outcome, cancellationToken: Token);
        var row = fit.Encoder.Transform(query);
        Assert.Equal(3, row.ColumnCount);
        Assert.Equal(0, row[0, 0], 1e-14);
        Assert.Equal(0, row[0, 1]);
        Assert.Equal(1, row[0, 2]);
        // scikit-learn 1.10.0, LogisticRegression(alpha=1, l1_ratio=0, solver="newton-cholesky", tol=1e-12).
        // The columns are standardized hours, site B and Other. The intercept has no penalty.
        Assert.Equal(0.516550, Assert.Single(fit.PredictProbabilities(query)), 1e-6);
    }

    [Fact]
    public void ChangingAHeldOutVisitPreservesTheEncoderAndCoefficients()
    {
        var plan = FeaturesForVisits("Other").Then(Classifiers.Logistic(1));
        FittedFrameLogistic Fit(double extreme)
        {
            var visits = Visits(extreme);
            var fit = plan.Fit(visits.SliceRows(0, 4), Outcome, cancellationToken: Token);
            var query = visits.SliceRows(4, 1);
            Assert.Single(fit.PredictProbabilities(query));
            var hours = Assert.IsType<FittedNumericFeature>(fit.Encoder.Features[0]);
            Assert.Equal(4d / 3, hours.FillValue, 1e-14);
            Assert.NotNull(hours.Standardizer);
            Assert.Equal(4d / 3, hours.Standardizer.Means[0], 1e-14);
            Assert.Equal(Math.Sqrt(2d / 3), hours.Standardizer.Scales[0], 1e-14);
            var sites = Assert.IsType<FittedTreatmentFeature>(fit.Encoder.Features[1]);
            Assert.Equal(["A", "B", "Other"], sites.Levels.Keys);
            return fit;
        }

        var high = Fit(1000);
        var low = Fit(-1000);
        Assert.Equal(high.Model.Intercept, low.Model.Intercept);
        Assert.Equal(high.Model.Slopes, low.Model.Slopes);
    }

    [Theory]
    [InlineData(0, 1, 0.75)]
    [InlineData(1, 0, 0.25)]
    public void TheProbabilityRefersToTheChosenEvent(double positive, double negative, double probability)
    {
        // A constant predictor leaves only the intercept, so the event probability is its training share.
        ReadOnlyDataFrame train =
        [
            ReadOnlySeries.Create([2d, 2, 2, 2], "hours"),
            ReadOnlySeries.Create([0d, 0, 1, 0], "outcome"),
        ];
        var classifier = Classifiers.Logistic(1, new LabelRule(positive, negative));
        var fit = Features.Combine(Hours.ImputeMean()).Then(classifier).Fit(train, Outcome, cancellationToken: Token);
        var query = train.SelectColumns(Hours).SliceRows(0, 1);
        Assert.Equal(probability, Assert.Single(fit.PredictProbabilities(query)), 1e-8);
        Assert.Equal(Math.Log(probability / (1 - probability)), Assert.Single(fit.PredictLogOdds(query)), 1e-7);
        Assert.Equal(0, Assert.Single(fit.PredictLabels(query)));
    }

    [Theory]
    [InlineData(0.5, true, 0)]
    [InlineData(0.5, false, 1)]
    [InlineData(0.6, true, 1)]
    public void ZeroCanBeTheEventAndTheRuleDecidesTies(double threshold, bool tieIsPositive, double decision)
    {
        var rule = new LabelRule(positiveLabel: 0, negativeLabel: 1, threshold, tieIsPositive);
        var plan = Features.Combine(Hours.ImputeMean()).Then(Classifiers.Logistic(1, rule));
        ReadOnlyDataFrame train =
        [
            ReadOnlySeries.Create([3d, 3], "hours"),
            ReadOnlySeries.Create([1d, 0], "outcome"),
        ];
        var fit = plan.Fit(train, Outcome, cancellationToken: Token);
        var query = train.SelectColumns(Hours).SliceRows(0, 1);
        Assert.Equal(rule, plan.LabelRule);
        Assert.Equal(rule, fit.LabelRule);
        Assert.Equal(0, Assert.Single(fit.PredictLogOdds(query)));
        Assert.Equal(0.5, Assert.Single(fit.PredictProbabilities(query)));
        Assert.Equal(decision, Assert.Single(fit.PredictLabels(query)));
    }

    [Fact]
    public void InvalidLabelsRolesAndFitRequestsFail()
    {
        var plan = FeaturesForVisits().Then(Classifiers.Logistic(1));
        var train = Visits();
        Assert.Throws<ArgumentNullException>("classifier", () => FeaturesForVisits().Then((LogisticClassifier)null!));
        Assert.Throws<ArgumentException>(() => plan.Fit(train, Hours, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => plan.Fit(train, Outcome, splitKey: Site, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => plan.Fit(train, Outcome, splitKey: Outcome, cancellationToken: Token));
        var invalid = train.WithColumn(ReadOnlySeries.Create([1d, 0, 42, 0, 1], "invalid"));
        var error = Assert.Throws<ArgumentException>("train", () =>
            plan.Fit(invalid, Col.Named<double>("invalid"), cancellationToken: Token));
        Assert.Contains("'invalid'", error.Message, StringComparison.Ordinal);
        Assert.Contains("row 2", error.Message, StringComparison.Ordinal);
        var oneLabel = train.WithColumn(ReadOnlySeries.Create([1d, 1, 1, 1, 1], "ones"));
        Assert.Throws<ArgumentException>("train", () =>
            plan.Fit(oneLabel, Col.Named<double>("ones"), cancellationToken: Token));
        Assert.Throws<NotSupportedException>(() =>
            plan.Fit(oneLabel, Outcome, weights: Col.Named<double>("ones"), cancellationToken: Token));
        using var source = new CancellationTokenSource();
        source.Cancel();
        var canceled = Assert.Throws<OperationCanceledException>(() =>
            plan.Fit(train, Outcome, cancellationToken: source.Token));
        Assert.Equal(source.Token, canceled.CancellationToken);
    }

    [Fact]
    public void PredictionsAcceptEmptyRowsAndProtectCallerStorageOnFailure()
    {
        var fit = FeaturesForVisits().Then(Classifiers.Logistic(1))
            .Fit(Visits().SliceRows(0, 4), Outcome, cancellationToken: Token);
        var empty = Visits().SliceRows(0, 0);
        Assert.Empty(fit.PredictLogOdds(empty));
        Assert.Empty(fit.PredictProbabilities(empty));
        Assert.Empty(fit.PredictLabels(empty));
        fit.PredictLabelsInto(empty, []);

        double[] values = [1, 2];
        ReadOnlyDataFrame query = [Series.Create(values, "hours"), Series.Create(["A", "C"], "site")];
        Assert.Throws<ArgumentException>("destination", () => fit.PredictLogOddsInto(query, values));
        Assert.Throws<ArgumentException>("destination", () => fit.PredictLabelsInto(query, []));
        double[] destination = [7, 8];
        Assert.Throws<ArgumentException>(() => fit.PredictProbabilitiesInto(query, destination));
        Assert.Equal([7d, 8], destination);
        Assert.Equal([1d, 2], values);
    }
}
