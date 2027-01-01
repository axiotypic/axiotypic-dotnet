// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.MachineLearning;

public sealed class OneVersusRestTests
{
    private static readonly ClassLabels s_classes = new("A", "B", "C");
    private static readonly Tensor<double> s_x = Matrix(2, 1, 9, 2, 8, 3, 5, 4, 7, 5, 6, 6, 4, 7, 1, 8, 2, 9, 3);
    private static readonly string[] s_y = ["A", "A", "B", "A", "B", "C", "B", "C", "C"];

    // Gives a log odds of negative infinity. Features must be finite.
    private const double Never = -1e300;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0.6, 0.3, 0.3, 0.5, 0.25, 0.25, "A")]
    [InlineData(0.1, 0.2, 0.5, 0.125, 0.25, 0.625, "C")]
    [InlineData(0.9, 0.9, 0.6, 0.375, 0.375, 0.25, "A")]
    [InlineData(0.4, 0.4, 0, 0.5, 0.5, 0, "A")]
    [InlineData(0, 0.4, 0.4, 0, 0.5, 0.5, "B")]
    [InlineData(0, 0, 0.01, 0, 0, 1, "C")]
    [InlineData(0, 0, 0, 1.0 / 3, 1.0 / 3, 1.0 / 3, "A")]
    public void EachProbabilityIsDividedByTheTotal(double a, double b, double c, double first, double second, double third,
        string label)
    {
        var x = Matrix(3, LogOdds(a), LogOdds(b), LogOdds(c));
        var model = Fitted();
        var probabilities = model.PredictProbabilities(x);
        Assert.Equal([1, 3], probabilities.Lengths.ToArray());
        AssertClose([first, second, third], probabilities.ToArray(), 1e-15);
        Assert.Equal([label], model.PredictLabels(x));
    }

    [Fact]
    public void ExtremeLogOddsKeepTheirRatio()
    {
        // Each separate probability is exp(s) to within rounding, and all of them round to 0.
        var model = Fitted();
        var x = Matrix(3, -800, -801, -900, 800, -800, -800, 800, 900, -5, -1e200, -1e201, -1e202);
        var large = 1 / (1 + Math.Exp(-1));
        var probabilities = model.PredictProbabilities(x);
        AssertClose([large, 1 - large, Math.Exp(-100) * large, 1, 0, 0], probabilities.ToArray()[..6], 1e-15);

        // Two probabilities that both round to 1 tie, so the class declared first wins.
        Assert.Equal(probabilities[2, 0], probabilities[2, 1]);
        Assert.Equal(["A", "A", "A", "A"], model.PredictLabels(x));
        Assert.Equal(-Math.Log(Math.Exp(-100) * large),
            Metrics.MulticlassLogLoss(["C"], model.PredictProbabilities(Matrix(3, -800, -801, -900)), s_classes), 1e-12);

        // The raw scores keep what the probabilities lose.
        Assert.Equal(x.ToArray(), model.PredictLogOdds(x).ToArray());
    }

    [Fact]
    public void EveryRowIsAProbabilityDistribution()
    {
        var random = new Philox(1492);
        var values = new double[3 * 1000];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = (random.NextDouble() - 0.5) * Math.Pow(10, (i % 7) - 3);
        }

        var probabilities = Fitted().PredictProbabilities(Matrix(3, values)).ToArray();
        for (var row = 0; row < 1000; row++)
        {
            double[] separate = [.. values[(3 * row)..(3 * row + 3)].Select(s => 1 / (1 + Math.Exp(-s)))];
            var actual = probabilities[(3 * row)..(3 * row + 3)];
            Assert.Equal(1, actual.Sum(), 1e-15);
            Assert.All(actual, value => Assert.InRange(value, 0, 1));
            if (separate.Sum() > 1e-300)
            {
                AssertClose([.. separate.Select(p => p / separate.Sum())], actual, 1e-14);
            }
        }
    }

    [Fact]
    public void EachModelEqualsOneFittedAlone()
    {
        var classifier = Classifiers.Logistic(0.3, new LabelRule(positiveLabel: -5, negativeLabel: 7));
        var model = Classifiers.OneVersusRest(s_classes, classifier).Fit(s_x, s_y, cancellationToken: Token);
        Assert.Equal((3, 2), (model.Models.Count, model.FeatureCount));
        Assert.Same(s_classes, model.Classes);
        AssertMatches(model, position => classifier.Fit(s_x,
            [.. s_y.Select(label => label == s_classes.Labels[position] ? -5.0 : 7)], cancellationToken: Token));
    }

    [Fact]
    public void WeightsReachEachModel()
    {
        double[] weights = [1, 2, 0.5, 3, 1, 0, 2, 1, 4];
        var classifier = Classifiers.Logistic(0.3);
        var plan = Classifiers.OneVersusRest(s_classes, classifier);
        Assert.True(plan.AcceptsWeights);
        var model = plan.FitWeighted(s_x, s_y, weights, cancellationToken: Token);
        AssertMatches(model, position => classifier.FitWeighted(s_x,
            [.. s_y.Select(label => label == s_classes.Labels[position] ? 1.0 : 0)], weights, cancellationToken: Token));
    }

    [Fact]
    public void ATinyPositiveShareDoesNotBecomeZero()
    {
        // The smallest positive weight. Each separate model and the class shares keep its probability above 0.
        string[] y = ["A", "B", "C"];
        double[] weights = [0.75, 0.75, double.Epsilon];
        var x = Matrix(1, 1, 2, 3);
        var probabilities = Classifiers.OneVersusRest(s_classes, Classifiers.PositiveShare())
            .FitWeighted(x, y, weights, cancellationToken: Token).PredictProbabilities(Matrix(1, 0));
        Assert.Equal([0.5, 0.5, double.Epsilon], probabilities.ToArray());
        Assert.Equal(Classifiers.ClassShares(s_classes).FitWeighted(x, y, weights, cancellationToken: Token)
            .PredictProbabilities(Matrix(1, 0)).ToArray(), probabilities.ToArray());
        Assert.Equal(744.44, Metrics.MulticlassLogLoss(["C"], probabilities, s_classes), 0.01);
    }

    [Fact]
    public void TheModelsGetTheSameRowsAndSettings()
    {
        var classifier = new ColumnClassifier();
        var plan = Classifiers.OneVersusRest(s_classes, classifier);
        plan.FitWeighted(Matrix(1, 1, 2, 3, 4), ["C", "A", "B", "A"], [2, 1, 1, 0],
            new FitOptions { Seed = 8, MaxDegreeOfParallelism = 3 }, Token);
        Assert.Equal(3, classifier.Fits.Count);
        Assert.Equal([[0, 1, 0, 1], [0, 0, 1, 0], [1, 0, 0, 0]], classifier.Fits.Select(fit => fit.Targets));
        Assert.All(classifier.Fits, fit =>
        {
            // The row without weight stays, because the classifier can depend on the position of each row.
            Assert.Equal([1, 2, 3, 4], fit.Features);
            Assert.Equal([2, 1, 1, 0], fit.Weights!);
            Assert.Equal((8UL, 3), (fit.Options.Seed, fit.Options.MaxDegreeOfParallelism));
            Assert.Equal(Token, fit.Cancellation);
        });

        // Without a seed, the run chooses one for every model.
        classifier.Fits.Clear();
        plan.Fit(Matrix(1, 1, 2, 3), ["A", "B", "C"], cancellationToken: Token);
        Assert.NotNull(classifier.Fits[0].Options.Seed);
        Assert.Single(classifier.Fits.Select(fit => fit.Options.Seed).Distinct());
        Assert.All(classifier.Fits, fit => Assert.Equal((null, Token), (fit.Weights, fit.Cancellation)));
    }

    [Theory]
    [InlineData("A", "C", "B")]
    [InlineData("B", "A", "C")]
    [InlineData("B", "C", "A")]
    [InlineData("C", "A", "B")]
    [InlineData("C", "B", "A")]
    public void AnotherOrderMovesOnlyTheColumns(string first, string second, string third)
    {
        var classifier = Classifiers.Logistic(0.3);
        var expected = Classifiers.OneVersusRest(s_classes, classifier).Fit(s_x, s_y, cancellationToken: Token);
        var classes = new ClassLabels(first, second, third);
        var actual = Classifiers.OneVersusRest(classes, classifier).Fit(s_x, s_y, cancellationToken: Token);
        var (p, q) = (expected.PredictProbabilities(s_x), actual.PredictProbabilities(s_x));
        for (var row = 0; row < s_y.Length; row++)
        {
            foreach (var label in classes.Labels)
            {
                Assert.Equal(p[row, s_classes.IndexOf(label)], q[row, classes.IndexOf(label)], 1e-15);
            }
        }

        Assert.Equal(expected.PredictLabels(s_x), actual.PredictLabels(s_x));
    }

    [Fact]
    public void TheBaselineForTwoLabelsGivesTheClassShares()
    {
        string[] y = ["C", "A", "A", "B", "A", "C", "A", "A"];
        var x = Matrix(1, 1, 2, 3, 4, 5, 6, 7, 8);
        var model = Classifiers.OneVersusRest(s_classes, Classifiers.PositiveShare()).Fit(x, y, cancellationToken: Token);
        AssertClose([0.625, 0.125, 0.25], model.PredictProbabilities(Matrix(1, 0)).ToArray(), 1e-15);
    }

    [Fact]
    public void TwoClassesMatchOneLogisticModel()
    {
        // The second model is the first with its signs changed, so the two probabilities already add up to 1.
        var classifier = Classifiers.Logistic(0.3);
        string[] y = [.. s_y.Select(label => label == "A" ? "A" : "other")];
        var model = Classifiers.OneVersusRest(new("A", "other"), classifier).Fit(s_x, y, cancellationToken: Token);
        var alone = classifier.Fit(s_x, [.. y.Select(label => label == "A" ? 1.0 : 0)], cancellationToken: Token);
        AssertClose([.. alone.PredictProbabilities(s_x).SelectMany(p => new[] { p, 1 - p })],
            model.PredictProbabilities(s_x).ToArray(), 1e-7);
    }

    [Fact]
    public void AMissingClassStopsTheCallBeforeAnyFit()
    {
        var classifier = new ColumnClassifier();
        var plan = Classifiers.OneVersusRest(s_classes, classifier);
        var x = Matrix(1, 1, 2, 3, 4);
        var error = Assert.Throws<ArgumentException>("targets",
            () => plan.Fit(x, ["A", "C", "A", "C"], cancellationToken: Token));
        Assert.Contains("class 'B'", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>("targets",
            () => plan.FitWeighted(x, ["A", "B", "C", "C"], [1, 0, 1, 2], cancellationToken: Token));

        // The first fold holds out the only row of B.
        var folds = Assert.Throws<ArgumentException>(() => Validation.CrossValidate(
            new ValidationScores(ValidationScore.LogLoss), plan, x, ["B", "A", "C", "A"], Splits.KFold(4, shuffle: false),
            cancellationToken: Token));
        Assert.Contains("fold 0", folds.Message, StringComparison.Ordinal);
        Assert.Contains("'B'", folds.Message, StringComparison.Ordinal);
        Assert.Empty(classifier.Fits);
    }

    [Fact]
    public void ValidationFitsEachFoldToTheOtherRows()
    {
        var plan = Classifiers.OneVersusRest(s_classes, Classifiers.Logistic(0.3));
        var scores = new ValidationScores(ValidationScore.LogLoss, ValidationScore.MulticlassAccuracy);
        var result = Validation.CrossValidate(scores, plan, s_x, s_y, Splits.KFold(9, shuffle: false),
            cancellationToken: Token);
        for (var held = 0; held < 9; held++)
        {
            int[] rows = [.. Enumerable.Range(0, 9).Where(row => row != held)];
            double[] values = [.. rows.SelectMany(row => new[] { s_x[row, 0], s_x[row, 1] })];
            var expected = plan.Fit(Matrix(2, values), [.. rows.Select(row => s_y[row])], cancellationToken: Token)
                .PredictProbabilities(Matrix(2, s_x[held, 0], s_x[held, 1])).ToArray();
            AssertClose(expected, [result.Probabilities[held, 0], result.Probabilities[held, 1],
                result.Probabilities[held, 2]], 1e-15);
        }
    }

    [Fact]
    public void APipelineAndAComparisonOfPlansTakeTheClassifier()
    {
        var plans = new[] { 100, 0.3 }.Select(penalty => Pipeline.Start(Transforms.Standardize())
            .Then(Classifiers.OneVersusRest(s_classes, Classifiers.Logistic(penalty)))).ToArray();
        var choice = Validation.SelectBest(new ValidationScores(ValidationScore.LogLoss), plans, s_x, s_y,
            Splits.KFold(9), new FitOptions { Seed = 4 }, cancellationToken: Token);
        Assert.Equal(1, choice.BestIndex);
        Assert.Equal(3, choice.Model.Model.Models.Count);

        // The binary classifier can also bring its own scales.
        var inside = Classifiers.OneVersusRest(s_classes,
            Pipeline.Start(Transforms.Standardize()).Then(Classifiers.Logistic(0.3)));
        AssertClose(choice.Model.PredictProbabilities(s_x).ToArray(),
            inside.Fit(s_x, s_y, cancellationToken: Token).PredictProbabilities(s_x).ToArray(), 1e-15);
    }

    [Fact]
    public void AThresholdOfItsOwnIsRejected()
    {
        foreach (var threshold in new[] { 0, 0.4999, 0.9, 1 })
        {
            var error = Assert.Throws<ArgumentException>("classifier", () => Classifiers.OneVersusRest(s_classes,
                Classifiers.Logistic(1, new LabelRule(threshold: threshold))));
            Assert.Contains("threshold", error.Message, StringComparison.Ordinal);
        }

        Assert.Throws<ArgumentNullException>("classes",
            () => Classifiers.OneVersusRest(null!, Classifiers.PositiveShare()));
        Assert.Throws<ArgumentNullException>("classifier",
            () => Classifiers.OneVersusRest<PositiveShareClassificationModel>(s_classes, null!));

        // The rule for a tie has no effect.
        var x = Matrix(3, 0, 0, Never);
        Assert.Equal(["A"], Fitted(new ColumnClassifier(new LabelRule(tieIsPositive: false))).PredictLabels(x));
    }

    [Fact]
    public void AClassifierWithoutWeightsIsNamed()
    {
        var plan = Classifiers.OneVersusRest(s_classes, new ColumnClassifier { AcceptsWeights = false });
        Assert.False(plan.AcceptsWeights);
        var error = Assert.Throws<NotSupportedException>(
            () => plan.FitWeighted(Matrix(1, 1, 2, 3), ["A", "B", "C"], [1, 2, 3], cancellationToken: Token));
        Assert.Contains("'ColumnClassifier'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AModelThatBreaksTheContractStopsTheFit()
    {
        var other = new ColumnClassifier { ModelRule = new LabelRule(0, 1) };
        var narrow = new ColumnClassifier { ModelWidth = 2 };
        foreach (var (classifier, problem) in new[] { (other, "label rule"), (narrow, "3 and not 2") })
        {
            var error = Assert.Throws<InvalidOperationException>(() => Fitted(classifier));
            Assert.StartsWith("The fit for class 'A' failed: ", error.Message, StringComparison.Ordinal);
            Assert.Contains(problem, error.Message, StringComparison.Ordinal);
            Assert.Single(classifier.Fits);
        }

        var model = Fitted();
        Assert.Throws<OverflowException>(() => model.PredictProbabilities(Matrix(3, 1, 1e300, 2)));
        Assert.Throws<OverflowException>(() => model.PredictLabels(Matrix(3, 1, 1e300, 2)));
        Assert.Throws<OverflowException>(() => model.PredictLogOdds(Matrix(3, 1, 1e300, 2)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFailedFitNamesItsClass(bool weighted)
    {
        var failure = new ArgumentException("Every row has the label 0.");
        var classifier = new ColumnClassifier();
        classifier.OnFit = () =>
        {
            if (classifier.Fits.Count == 2)
            {
                throw failure;
            }
        };
        var plan = Classifiers.OneVersusRest(s_classes, classifier);
        var x = Matrix(1, 1, 2, 3);
        string[] y = ["A", "B", "C"];
        var error = Assert.Throws<InvalidOperationException>(() => weighted
            ? plan.FitWeighted(x, y, [1, 2, 3], cancellationToken: Token) : plan.Fit(x, y, cancellationToken: Token));
        Assert.Equal("The fit for class 'B' failed: " + failure.Message, error.Message);
        Assert.Same(failure, error.InnerException);
        Assert.Equal(2, classifier.Fits.Count);
        Assert.Equal(weighted, classifier.Fits[1].Weights is not null);
    }

    [Fact]
    public void AFailedFitTellsTwoLongLabelsApart()
    {
        var start = new string('x', 64);
        var classes = new ClassLabels("A", start + "B", start + "C");
        foreach (var position in new[] { 1, 2 })
        {
            var classifier = new ColumnClassifier();
            classifier.OnFit = () =>
            {
                if (classifier.Fits.Count == position + 1)
                {
                    throw new InvalidOperationException("No fit.");
                }
            };
            var error = Assert.Throws<InvalidOperationException>(() => Classifiers.OneVersusRest(classes, classifier)
                .Fit(Matrix(1, 1, 2, 3), [.. classes.Labels], cancellationToken: Token));
            Assert.Equal($"The fit for class '{start}...' at position {position} failed: No fit.", error.Message);
        }
    }

    [Fact]
    public void AFitThatMissesItsToleranceNamesItsClassThePlanAndTheFold()
    {
        var plan = Classifiers.OneVersusRest(s_classes, Classifiers.Logistic(penalty: 0.001, maxIterations: 1));
        var error = Assert.Throws<InvalidOperationException>(() => plan.Fit(s_x, s_y, cancellationToken: Token));
        Assert.StartsWith("The fit for class 'A' failed: The logistic fit did not reach its tolerance", error.Message,
            StringComparison.Ordinal);

        var search = Assert.Throws<InvalidOperationException>(() => Validation.SelectBest(
            new ValidationScores(ValidationScore.LogLoss), [plan], s_x, s_y, Splits.KFold(9, shuffle: false),
            cancellationToken: Token));
        Assert.StartsWith("The plan at index 0 failed on fold 0: The fit for class 'A' failed: ", search.Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void MissingFeaturesDependOnTheClassifier()
    {
        Assert.False(Classifiers.OneVersusRest(s_classes, Classifiers.Logistic(1)).AcceptsMissingFeatures);
        Assert.False(Fitted().AcceptsMissingFeatures);
        Assert.Throws<ArgumentException>("features", () => Fitted().PredictProbabilities(Matrix(3, 1, double.NaN, 2)));

        var plan = Classifiers.OneVersusRest(s_classes, new ColumnClassifier { AcceptsMissingFeatures = true });
        Assert.True(plan.AcceptsMissingFeatures);
        var model = plan.Fit(Matrix(3, 1, double.NaN, 3, 4, 5, 6, 7, 8, 9), ["A", "B", "C"], cancellationToken: Token);
        Assert.True(model.AcceptsMissingFeatures);
        Assert.Equal(["C"], model.PredictLabels(Matrix(3, double.NaN, double.NaN, 2)));
        Assert.Throws<ArgumentException>("features",
            () => model.PredictLabels(Matrix(3, 1, double.PositiveInfinity, 2)));
    }

    [Fact]
    public void InvalidInputsNameTheirParameter()
    {
        var classifier = new ColumnClassifier();
        var plan = Classifiers.OneVersusRest(s_classes, classifier);
        string[] y = ["A", "B", "C"];
        Assert.Throws<ArgumentNullException>("features", () => plan.Fit(null!, y, cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("targets", () => plan.Fit(Matrix(1, 1, 2, 3), null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets", () => plan.Fit(Matrix(1, 1, 2), y, cancellationToken: Token));
        Assert.Throws<ArgumentException>("targets",
            () => plan.Fit(Matrix(1, 1, 2, 3), ["A", "B", "D"], cancellationToken: Token));
        Assert.Throws<ArgumentException>("features",
            () => plan.Fit(Matrix(1, 1, double.NaN, 3), y, cancellationToken: Token));
        Assert.Throws<ArgumentException>("weights",
            () => plan.FitWeighted(Matrix(1, 1, 2, 3), y, [1, -1, 1], cancellationToken: Token));
        Assert.Empty(classifier.Fits);

        var model = Fitted();
        Assert.Throws<ArgumentNullException>("features", () => model.PredictLogOdds(null!));
        Assert.Throws<ArgumentException>("features", () => model.PredictLogOdds(Matrix(2, 1, 2)));
        Assert.Throws<ArgumentException>("features", () => model.PredictLogOdds(Matrix(3, 1, double.NaN, 3)));
        Assert.Throws<ArgumentException>("destination",
            () => model.PredictProbabilitiesInto(Matrix(3, 1, 2, 3).AsReadOnlyTensorSpan(), new double[2]));
        Assert.Equal([0, 3], model.PredictLogOdds(Matrix(3)).Lengths.ToArray());
        Assert.Empty(model.PredictLabels(Matrix(3)));
    }

    [Fact]
    public void CancellationStopsBeforeTheNextModel()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);

        // This classifier does not look at the token.
        var classifier = new ColumnClassifier();
        classifier.OnFit = () =>
        {
            if (classifier.Fits.Count == 2)
            {
                source.Cancel();
            }
        };
        var plan = Classifiers.OneVersusRest(s_classes, classifier);
        Assert.ThrowsAny<OperationCanceledException>(
            () => plan.Fit(Matrix(1, 1, 2, 3), ["A", "B", "C"], cancellationToken: source.Token));
        Assert.Equal(2, classifier.Fits.Count);
        Assert.ThrowsAny<OperationCanceledException>(
            () => plan.Fit(Matrix(1, 1, 2, 3), ["A", "B", "C"], cancellationToken: source.Token));
        Assert.Equal(2, classifier.Fits.Count);
    }

    [Fact]
    public void OnlyTheCancellationOfTheCallerKeepsItsException()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var canceled = new OperationCanceledException("Stopped.", source.Token);
        var classifier = new ColumnClassifier { OnFit = () => throw canceled };
        var plan = Classifiers.OneVersusRest(s_classes, classifier);

        // Nobody canceled this call, so the fit failed for a reason of its own.
        var error = Assert.Throws<InvalidOperationException>(
            () => plan.Fit(Matrix(1, 1, 2, 3), ["A", "B", "C"], cancellationToken: source.Token));
        Assert.Equal("The fit for class 'A' failed: Stopped.", error.Message);

        classifier.OnFit = () =>
        {
            source.Cancel();
            throw canceled;
        };
        Assert.Same(canceled, Assert.Throws<OperationCanceledException>(
            () => plan.Fit(Matrix(1, 1, 2, 3), ["A", "B", "C"], cancellationToken: source.Token)));
    }

    [Fact]
    public void AMatrixWithGapsGivesTheSameModel()
    {
        // Every second column of a wider matrix.
        var wide = new double[9 * 4];
        Array.Fill(wide, double.NaN);
        for (var row = 0; row < 9; row++)
        {
            (wide[4 * row], wide[4 * row + 1]) = (s_x[row, 0], s_x[row, 1]);
        }

        var plan = Classifiers.OneVersusRest(s_classes, Classifiers.Logistic(0.3));
        var view = new ReadOnlyTensorSpan<double>(wide, [9, 4]).Slice(.., ..2);
        var model = plan.FitSpan(view, s_y, cancellationToken: Token);
        var expected = plan.Fit(s_x, s_y, cancellationToken: Token).PredictProbabilities(s_x).ToArray();
        var actual = new double[27];
        model.PredictProbabilitiesInto(view, actual);
        Assert.Equal(expected, actual);
    }

    // The raw scores must be equal. The probabilities and labels follow from them by the rule.
    private static void AssertMatches<TModel>(OneVersusRestClassificationModel<TModel> model, Func<int, TModel> fitAlone)
        where TModel : IBinaryClassificationModel
    {
        TModel[] alone = [fitAlone(0), fitAlone(1), fitAlone(2)];
        var scores = model.PredictLogOdds(s_x);
        var probabilities = model.PredictProbabilities(s_x);
        var labels = model.PredictLabels(s_x);
        double[][] logOdds = [.. alone.Select(one => one.PredictLogOdds(s_x))];
        double[][] separate = [.. alone.Select(one => one.PredictProbabilities(s_x))];
        for (var row = 0; row < s_y.Length; row++)
        {
            double[] values = [.. separate.Select(column => column[row])];
            for (var k = 0; k < 3; k++)
            {
                Assert.Equal(logOdds[k][row], scores[row, k]);
                Assert.Equal(values[k] / values.Sum(), probabilities[row, k], 1e-15);
            }

            Assert.Equal(s_classes.Labels[Array.IndexOf(values, values.Max())], labels[row]);
        }
    }

    // Three models, where the model of each class returns one column of the features as its log odds.
    private static OneVersusRestClassificationModel<ColumnModel> Fitted(ColumnClassifier? classifier = null) =>
        Classifiers.OneVersusRest(s_classes, classifier ?? new ColumnClassifier())
            .Fit(Matrix(3, 1, 2, 3, 4, 5, 6, 7, 8, 9), ["A", "B", "C"], cancellationToken: Token);

    private static double LogOdds(double probability) =>
        probability == 0 ? Never : Math.Log(probability / (1 - probability));

    private static void AssertClose(double[] expected, double[] actual, double tolerance)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], tolerance);
        }
    }

    private static Tensor<double> Matrix(int columns, params double[] values) =>
        Tensor.Create(values, [values.Length / columns, columns]);

    private sealed record Fit(double[] Features, double[] Targets, double[]? Weights, FitOptions Options,
        CancellationToken Cancellation);

    // Keeps the inputs of each fit. The model of fit k returns column k of the features.
    private sealed class ColumnClassifier(LabelRule? rule = null) : IWeightedBinaryClassifier<ColumnModel>
    {
        public List<Fit> Fits { get; } = [];

        public Action? OnFit { get; set; }

        public LabelRule? ModelRule { get; init; }

        public int? ModelWidth { get; init; }

        public bool AcceptsWeights { get; init; } = true;

        public bool AcceptsMissingFeatures { get; init; }

        public LabelRule LabelRule { get; } = rule ?? new LabelRule();

        public ColumnModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) =>
            Record(features, targets, null, options, cancellationToken);

        public ColumnModel FitWeighted(Tensor<double> features, double[] targets, double[] weights,
            FitOptions? options = null, CancellationToken cancellationToken = default) =>
            Record(features, targets, weights, options, cancellationToken);

        private ColumnModel Record(Tensor<double> features, double[] targets, double[]? weights, FitOptions? options,
            CancellationToken cancellationToken)
        {
            Fits.Add(new(features.ToArray(), targets, weights, options!, cancellationToken));
            OnFit?.Invoke();
            return new(ModelWidth ?? (int)features.Lengths[1], ModelRule ?? LabelRule, Fits.Count - 1,
                AcceptsMissingFeatures);
        }
    }

    private sealed class ColumnModel(int width, LabelRule rule, int column, bool acceptsMissing)
        : BinaryClassificationModel(width, rule)
    {
        public override bool AcceptsMissingFeatures => acceptsMissing;

        protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
        {
            for (var row = 0; row < destination.Length; row++)
            {
                destination[row] = features[row, column] switch
                {
                    Never => double.NegativeInfinity,
                    1e300 => double.NaN,
                    double.NaN => 0,
                    var value => value,
                };
            }
        }
    }
}
