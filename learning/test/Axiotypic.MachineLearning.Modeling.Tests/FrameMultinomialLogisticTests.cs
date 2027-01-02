// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

public sealed class FrameMultinomialLogisticTests
{
    private static readonly ColumnRef<double> Hours = Col.Named<double>("hours");
    private static readonly ColumnRef<string> Site = Col.Named<string>("site");
    private static readonly ColumnRef<string> Outcome = Col.Named<string>("outcome");
    private static readonly ColumnRef<string> Id = Col.Named<string>("id");
    private static readonly ClassLabels s_classes = new("late", "missed", "on time");
    private static readonly string[] s_outcomes = ["on time", "late", "missed", "on time", "late", "on time"];
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static FeaturePlan FeaturesForVisits(string? unknownLevel = null) =>
        Features.Combine(Hours.ImputeMean().Standardize(), Site.Trim().Treatment("A", unknownLevel: unknownLevel));

    private static ReadOnlyDataFrame Visits(double extreme = 1000, string site = "C") =>
    [
        ReadOnlySeries.Create([0d, 2, double.NaN, 2, 4, 1, extreme], "hours"),
        ReadOnlySeries.Create([" A", "B", "A", "B", "B ", "A", site], "site"),
        ReadOnlySeries.Create([.. s_outcomes, "missed"], "outcome"),
        ReadOnlySeries.Create(["a", "b", "c", "d", "e", "f", "g"], "id"),
    ];

    private static ReadOnlyDataFrame Training => Visits().SliceRows(0, 6);

    private static double[] Values(Tensor<double> matrix)
    {
        var values = new double[matrix.FlattenedLength];
        matrix.FlattenTo(values);
        return values;
    }

    [Fact]
    public void AColumnIndexFindsTheSlopeOfEachClass()
    {
        var fit = FeaturesForVisits().Then(Classifiers.MultinomialLogistic(s_classes, penalty: 1))
            .Fit(Training, Outcome, cancellationToken: Token);
        var column = Assert.Single(fit.Encoder.Columns, column => column.DisplayName == "site[B]");
        ReadOnlyDataFrame sites = [ReadOnlySeries.Create([1d, 1], "hours"), ReadOnlySeries.Create(["A", "B"], "site")];
        var probabilities = fit.PredictProbabilities(sites);
        for (var k = 1; k < s_classes.Count; k++)
        {
            // Moving from the reference to site B changes the log odds of class k against class 0 by this much.
            var change = Math.Log(probabilities[1, k] / probabilities[1, 0]) - Math.Log(probabilities[0, k] / probabilities[0, 0]);
            Assert.NotInRange(change, -0.01, 0.01);
            Assert.Equal(fit.Model.Slopes[k, column.Index] - fit.Model.Slopes[0, column.Index], change, 1e-12);
        }
    }

    [Fact]
    public void OutputsMatchASeparateEncodingAndFit()
    {
        var features = FeaturesForVisits();
        var classifier = Classifiers.MultinomialLogistic(s_classes, penalty: 1);
        var plan = features.Then(classifier);
        Assert.Same(features, plan.Features);
        Assert.Same(classifier, plan.Classifier);
        Assert.Same(s_classes, plan.Classes);
        var fit = plan.Fit(Training, Outcome, splitKey: Id, cancellationToken: Token);
        Assert.Equal(s_classes, fit.Classes);
        Assert.Equal(["hours", "site"], fit.Inputs.Select(input => input.Name));
        Assert.Equal([typeof(double), typeof(string)], fit.Inputs.Select(input => input.ItemType));
        Assert.All(fit.Inputs, input => Assert.Equal(PredictorInputRoles.Predictor, input.Roles));

        // The filled hours are 0, 2, 1.8, 2, 4 and 1. The prepared columns are the standardized hours and site B.
        double[] filled = [0, 2, 1.8, 2, 4, 1];
        var scale = Math.Sqrt(filled.Average(value => (value - 1.8) * (value - 1.8)));
        double[] siteB = [0, 1, 0, 1, 1, 0];
        var matrix = Tensor.Create([.. filled.Zip(siteB, (hours, site) => new[] { (hours - 1.8) / scale, site })
            .SelectMany(row => row)], [6, 2]);
        var separate = classifier.Fit(matrix, s_outcomes, cancellationToken: Token);
        var expected = Values(separate.PredictProbabilities(matrix));

        // The predictors come in another order, with no outcome and no id.
        var predictors = Training.SelectColumns(Site, Hours);
        var probabilities = fit.PredictProbabilities(predictors);
        Assert.Equal([6, 3], probabilities.Lengths);
        var actual = Values(probabilities);
        Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second, 1e-8));
        Assert.Equal(actual, Values(fit.PredictProbabilities(Training)));
        var destination = new double[18];
        fit.PredictProbabilitiesInto(predictors, destination);
        Assert.Equal(actual, destination);

        string[] labels = [.. actual.Chunk(3).Select(row => s_classes.Labels[Array.IndexOf(row, row.Max())])];
        Assert.Equal(labels, fit.PredictLabels(predictors));
        Assert.Equal(separate.PredictLabels(matrix), fit.PredictLabels(predictors));
        Assert.True(labels.Distinct().Count() > 1);
    }

    [Fact]
    public void AnotherOrderOfTheClassesOnlyMovesTheColumns()
    {
        var reordered = new ClassLabels("on time", "late", "missed");
        FittedFrameMultinomialLogistic Fit(ClassLabels classes) =>
            FeaturesForVisits().Then(Classifiers.MultinomialLogistic(classes, penalty: 0.5, tolerance: 1e-12))
                .Fit(Training, Outcome, cancellationToken: Token);
        var first = Fit(s_classes).PredictProbabilities(Training);
        var second = Fit(reordered).PredictProbabilities(Training);
        for (var row = 0; row < 6; row++)
        {
            foreach (var label in s_classes.Labels)
            {
                Assert.Equal(first[row, s_classes.IndexOf(label)], second[row, reordered.IndexOf(label)], 1e-11);
            }
        }
    }

    [Fact]
    public void AnUnseenSiteNeedsAReservedLevel()
    {
        var classifier = Classifiers.MultinomialLogistic(s_classes, penalty: 1);
        var query = Visits(double.NaN).SliceRows(6, 1);
        var strict = FeaturesForVisits().Then(classifier).Fit(Training, Outcome, cancellationToken: Token);
        var error = Assert.Throws<ArgumentException>(() => strict.PredictProbabilities(query));
        Assert.Contains("site", error.Message, StringComparison.Ordinal);
        Assert.Contains("row 0", error.Message, StringComparison.Ordinal);

        // No training row has the reserved level, so its slopes stay zero. The mean fills the hours, so only the
        // intercepts are left.
        var fit = FeaturesForVisits("Other").Then(classifier).Fit(Training, Outcome, cancellationToken: Token);
        double[] powers = [.. fit.Model.Intercepts.ToArray().Select(Math.Exp)];
        Assert.Equal([1, 3], fit.PredictProbabilities(query).Lengths);
        var actual = Values(fit.PredictProbabilities(query));
        Assert.All(powers.Zip(actual), pair => Assert.Equal(pair.First / powers.Sum(), pair.Second, 1e-14));
        for (var k = 0; k < 3; k++)
        {
            Assert.Equal(0, fit.Model.Slopes[k, 2]);
        }
    }

    [Fact]
    public void AnExactTieGoesToTheClassDeclaredFirst()
    {
        // Every duration occurs once with each outcome, so the fit stays at zero and every probability is a third.
        ReadOnlyDataFrame train =
        [
            ReadOnlySeries.Create([1d, 1, 1, 3, 3, 3], "hours"),
            ReadOnlySeries.Create(["late", "missed", "on time", "on time", "missed", "late"], "outcome"),
        ];
        foreach (var classes in new[] { s_classes, new ClassLabels("missed", "on time", "late") })
        {
            var fit = Features.Combine(Hours.ImputeMean()).Then(Classifiers.MultinomialLogistic(classes, penalty: 1))
                .Fit(train, Outcome, cancellationToken: Token);
            Assert.All(Values(fit.PredictProbabilities(train)), p => Assert.Equal(1d / 3, p));
            Assert.All(fit.PredictLabels(train), label => Assert.Equal(classes.Labels[0], label));
        }
    }

    [Fact]
    public void WrongLabelsAreFoundAtTheirRowWithoutRepeatingThem()
    {
        var plan = FeaturesForVisits().Then(Classifiers.MultinomialLogistic(s_classes, penalty: 1));
        ArgumentException Fail(string?[] outcomes)
        {
            var train = Training.WithColumn(ReadOnlySeries.Create([.. outcomes.Select(outcome => outcome!)], "outcome"));
            return Assert.Throws<ArgumentException>("train", () => plan.Fit(train, Outcome, cancellationToken: Token));
        }

        // Labels match exactly, unlike the sites, which the plan trims.
        foreach (var label in new[] { "Sam Smith", "Late", " late" })
        {
            var unknown = Fail(["on time", "late", "missed", label, "late", "on time"]);
            Assert.Contains("'outcome'", unknown.Message, StringComparison.Ordinal);
            Assert.Contains("row 3", unknown.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(label, unknown.Message, StringComparison.Ordinal);
        }

        var missing = Fail(["on time", null, "missed", "late", "late", "on time"]);
        Assert.Contains("'outcome'", missing.Message, StringComparison.Ordinal);
        Assert.Contains("row 1", missing.Message, StringComparison.Ordinal);

        var absent = Fail(["on time", "late", "late", "late", "late", "on time"]);
        Assert.Contains("class 'missed'", absent.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ACategoricalOutcomeGivesTheSameFit()
    {
        var plan = FeaturesForVisits().Then(Classifiers.MultinomialLogistic(s_classes, penalty: 1));
        // The column's own categories, and their order, do not matter. Only the declared classes do.
        var categories = ReadOnlySeries.Create(s_outcomes, "outcome", ["on time", "unused", "missed", "late"]);
        Assert.True(categories.IsCategorical);
        var plain = plan.Fit(Training, Outcome, cancellationToken: Token);
        var categorical = plan.Fit(Training.WithColumn(categories), Outcome, cancellationToken: Token);
        Assert.Equal(Values(plain.PredictProbabilities(Training)), Values(categorical.PredictProbabilities(Training)));
    }

    [Fact]
    public void InvalidRolesAndFitRequestsFail()
    {
        var plan = FeaturesForVisits().Then(Classifiers.MultinomialLogistic(s_classes, penalty: 1));
        Assert.Throws<ArgumentNullException>("multinomialClassifier", () =>
            FeaturesForVisits().Then((MultinomialLogisticClassifier)null!));
        Assert.Throws<ArgumentNullException>("train", () => plan.Fit(null!, Outcome, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("target", () => plan.Fit(Training, null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>("train", () => plan.Fit(Training, Site, cancellationToken: Token));
        Assert.Throws<ArgumentException>("train", () =>
            plan.Fit(Training, Outcome, splitKey: Site, cancellationToken: Token));
        Assert.Throws<ArgumentException>("splitKey", () =>
            plan.Fit(Training, Outcome, splitKey: Outcome, cancellationToken: Token));
        Assert.Throws<ArgumentException>("train", () =>
            plan.Fit(Training.DropColumns(Outcome), Outcome, cancellationToken: Token));
        var numbers = Training.WithColumn(ReadOnlySeries.Create([1d, 2, 3, 1, 2, 3], "outcome"));
        Assert.Throws<ArgumentException>("train", () => plan.Fit(numbers, Outcome, cancellationToken: Token));
        using var source = new CancellationTokenSource();
        source.Cancel();
        var canceled = Assert.Throws<OperationCanceledException>(() =>
            plan.Fit(Training, Outcome, cancellationToken: source.Token));
        Assert.Equal(source.Token, canceled.CancellationToken);
    }

    [Fact]
    public void PredictionsAcceptEmptyRowsAndProtectCallerStorageOnFailure()
    {
        var fit = FeaturesForVisits().Then(Classifiers.MultinomialLogistic(s_classes, penalty: 1))
            .Fit(Training, Outcome, cancellationToken: Token);
        var empty = Training.SliceRows(0, 0);
        Assert.Equal([0, 3], fit.PredictProbabilities(empty).Lengths);
        Assert.Empty(fit.PredictLabels(empty));
        fit.PredictProbabilitiesInto(empty, []);
        Assert.Throws<ArgumentNullException>("data", () => fit.PredictProbabilities(null!));
        Assert.Throws<ArgumentNullException>("data", () => fit.PredictLabels(null!));

        double[] values = [1, 2, 3];
        ReadOnlyDataFrame valid = [Series.Create(values, "hours"), Series.Create(["A", "B", "A"], "site")];
        Assert.Throws<ArgumentException>("destination", () => fit.PredictProbabilitiesInto(valid, new double[3]));
        Assert.Throws<ArgumentException>("destination", () =>
            fit.PredictProbabilitiesInto(valid.SliceRows(0, 1), values));
        Assert.Equal([1d, 2, 3], values);

        ReadOnlyDataFrame query = [Series.Create([1d, 2], "hours"), Series.Create(["A", "C"], "site")];
        double[] destination = [1, 2, 3, 4, 5, 6];
        Assert.Throws<ArgumentException>(() => fit.PredictProbabilitiesInto(query, destination));
        Assert.Equal([1d, 2, 3, 4, 5, 6], destination);
    }
}
