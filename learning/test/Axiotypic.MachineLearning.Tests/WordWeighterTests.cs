// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning;

public sealed class WordWeighterTests
{
    // Two of the three documents contain red, two contain blue and one contains green.
    private static readonly string[] s_colors = ["red red", "red blue", "blue green"];

    // ln(4/3) + 1 and ln(4/2) + 1.
    private const double CommonWeight = 1.2876820724517809;
    private const double RareWeight = 1.6931471805599453;

    private static readonly JsonElement s_reference = ReferenceFile.Load("word_counts.json");

    private static readonly string[] s_documents =
        [.. s_reference.GetProperty("documents").EnumerateArray().Select(item => item.GetString()!)];

    private static readonly double[] s_targets = ReferenceFile.Doubles(s_reference.GetProperty("targets"));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheValuesMatchThoseMadeByHand()
    {
        var (counter, weighter) = Fit(s_colors);
        Assert.Equal(["blue", "green", "red"], counter.Words);
        Assert.Equal(3, weighter.FeatureCount);
        AssertClose([CommonWeight, RareWeight, CommonWeight], weighter.Weights.ToArray());

        // Two words with equal weights are each 1/√2. In "red red blue", red has 1 + ln 2 times the weight of blue.
        var weighted = weighter.Transform(counter.Transform([.. s_colors, "red red blue"]));
        AssertClose([0, 0, 1], Row(weighted, 0));
        AssertClose([0.7071067811865475, 0, 0.7071067811865475], Row(weighted, 1));
        AssertClose([0.6053485081062917, 0.7959605415681652, 0], Row(weighted, 2));
        AssertClose([0.5085423203783268, 0, 0.8610369959439764], Row(weighted, 3));
        Assert.All(Enumerable.Range(0, 4), row => Assert.Equal(1, Length(Row(weighted, row)), 1e-15));

        // Repeating a document can change its values. Red now has only (1 + ln 4) / (1 + ln 2) = 1.41 times the value of blue.
        var repeated = weighter.Transform(counter.Transform(["red red blue red red blue"]));
        AssertClose([0.5786669855009093, 0, 0.8155639275319197], Row(repeated, 0));

        static void AssertClose(double[] expected, double[] actual)
        {
            Assert.Equal(expected.Length, actual.Length);
            Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second, 1e-15));
        }
    }

    [Fact]
    public void AnEmptyDocumentCountsAsATrainingDocument()
    {
        // One of three documents has the word, so its weight is ln(4/2) + 1. Without the empty ones it would be 1.
        Assert.Equal(RareWeight, Assert.Single(Fit(["red", "", "?!"]).Weighter.Weights.ToArray()), 1e-15);
        Assert.Equal(1, Assert.Single(Fit(["red"]).Weighter.Weights.ToArray()));
    }

    [Fact]
    public void UnknownWordsChangeNothing()
    {
        var (counter, weighter) = Fit(s_colors);
        var before = weighter.Weights.ToArray();
        var weighted = weighter.Transform(counter.Transform(["", "pink", "red red blue", "pink red red pink blue"]));
        Assert.Equal(0, weighted.RowValues(0).Length + weighted.RowValues(1).Length);
        AssertSameBits(Row(weighted, 2), Row(weighted, 3));
        Assert.All(weighted.Values.ToArray(), value => Assert.True(double.IsFinite(value)));
        AssertSameBits(before, weighter.Weights.ToArray());
        Assert.Equal(0, weighter.Transform(counter.Transform([])).RowCount);
    }

    [Fact]
    public void TheValuesMatchScikitLearn()
    {
        // The other documents contain words that the training documents do not.
        var training = s_reference.GetProperty("weight_documents").GetInt32();
        var (counter, weighter) = Fit(s_documents[..training]);
        var expected = s_reference.GetProperty("word_weights").EnumerateObject().ToArray();
        Assert.Equal(expected.Select(word => word.Name), counter.Words);
        Assert.All(expected.Zip(weighter.Weights.ToArray()), pair => AssertRelative(pair.First.Value.GetDouble(), pair.Second));

        var weighted = weighter.Transform(counter.Transform(s_documents));
        var rows = s_reference.GetProperty("weighted_counts").EnumerateArray().ToArray();
        Assert.Equal(rows.Length, weighted.RowCount);
        for (var row = 0; row < rows.Length; row++)
        {
            var columns = weighted.RowColumns(row).ToArray();
            var values = columns.Zip(weighted.RowValues(row).ToArray()).ToDictionary(p => counter.Words[p.First], p => p.Second);
            Assert.Equal(rows[row].EnumerateObject().Count(), values.Count);
            Assert.All(rows[row].EnumerateObject(), word => AssertRelative(word.Value.GetDouble(), values[word.Name]));
        }

        static void AssertRelative(double expected, double actual) => Assert.Equal(expected, actual, 1e-12 * expected);
    }

    [Fact]
    public void HeldOutPredictionsMatchScikitLearn()
    {
        var plan = TextPipeline.Start(Transforms.CountWords(s_reference.GetProperty("min_documents").GetInt32()))
            .Then(Transforms.WeightWords()).Then(Regressors.SparseRidge(1, tolerance: 1e-12));
        var split = Splits.KFold(s_reference.GetProperty("folds").GetInt32(), shuffle: false);
        var report = Validation.CrossValidate(plan, s_documents, s_targets, split, cancellationToken: Token);
        var expected = ReferenceFile.Doubles(s_reference.GetProperty("held_out_weighted"));
        Assert.All(expected.Zip(report.Predictions), pair => Assert.Equal(pair.First, pair.Second, 1e-9));
    }

    [Fact]
    public void DenseFeaturesGiveTheSameValuesAndPredictions()
    {
        // Apply the definition to every entry of a dense matrix, zeros included.
        var (counter, weighter) = Fit(s_documents);
        var counts = counter.Transform(s_documents);
        var (rows, columns) = (counts.RowCount, counts.ColumnCount);
        var dense = new double[rows * columns];
        var documents = Enumerable.Range(0, columns).Select(j => Enumerable.Range(0, rows).Count(i => counts[i, j] > 0)).ToArray();
        for (var row = 0; row < rows; row++)
        {
            var values = dense.AsSpan(row * columns, columns);
            for (var column = 0; column < columns; column++)
            {
                values[column] = counts[row, column] == 0 ? 0
                    : (1 + Math.Log(counts[row, column])) * (Math.Log((1.0 + rows) / (1.0 + documents[column])) + 1);
            }

            var length = Length(values.ToArray());
            TensorPrimitives.Divide(values, length == 0 ? 1 : length, values);
        }

        var weighted = weighter.Transform(counts);
        for (var row = 0; row < rows; row++)
        {
            Assert.All(Row(weighted, row).Zip(dense[(row * columns)..((row + 1) * columns)]),
                pair => Assert.Equal(pair.Second, pair.First, 1e-15));
        }

        var x = Tensor.Create(dense, [rows, columns]);
        double[] labels = [.. s_targets.Select(target => target > 5 ? 1.0 : 0)];
        var logistic = Classifiers.Logistic(0.1, tolerance: 1e-10);
        var classifier = TextPipeline.Start(Transforms.CountWords()).Then(Transforms.WeightWords()).Then(logistic)
            .Fit(s_documents, labels, cancellationToken: Token);
        AssertEqual(logistic.Fit(x, labels, cancellationToken: Token).PredictProbabilities(x),
            classifier.PredictProbabilities(s_documents));
        var regression = TextPipeline.Start(Transforms.CountWords()).Then(Transforms.WeightWords())
            .Then(Regressors.SparseRidge(0.1, tolerance: 1e-12)).Fit(s_documents, s_targets, cancellationToken: Token);
        AssertEqual(Regressors.Ridge(0.1).Fit(x, s_targets, cancellationToken: Token).Predict(x), regression.Predict(s_documents));

        static void AssertEqual(double[] expected, double[] actual) =>
            Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second, 1e-8));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APipelineGivesTheSameBitsAsItsSteps(bool pairs)
    {
        var words = pairs ? Transforms.CountWordsAndPairs(2) : Transforms.CountWords(2);
        var start = TextPipeline.Start(words).Then(Transforms.WeightWords());
        var counter = words.Fit(s_documents);
        var weighter = Transforms.WeightWords().Fit(counter.Transform(s_documents));
        var features = weighter.Transform(counter.Transform(s_documents));
        string[] queries = ["The CAT sat, the cat", "", "nothing known", "cafe\u0301 dog dog"];
        var rows = weighter.Transform(counter.Transform(queries));

        var ridge = Regressors.SparseRidge(0.7).Fit(features, s_targets, cancellationToken: Token);
        var regression = start.Then(Regressors.SparseRidge(0.7)).Fit(s_documents, s_targets, cancellationToken: Token);
        AssertSameBits(weighter.Weights.ToArray(), regression.Weighter!.Weights.ToArray());
        Assert.Null(regression.Scaler);
        AssertSameBits(ridge.Slopes.ToArray(), regression.Model.Slopes.ToArray());
        var expected = ridge.Predict(rows);
        AssertSameBits(expected, regression.Predict(queries));
        var destination = new double[queries.Length];
        regression.PredictInto(queries, destination);
        AssertSameBits(expected, destination);

        // Without a known word, only the intercept is left.
        Assert.Equal(ridge.Intercept, expected[1]);
        Assert.Equal(ridge.Intercept, expected[2]);

        double[] labels = [.. s_targets.Select(target => target > 5 ? 1.0 : 0)];
        var logistic = Classifiers.Logistic(0.1).Fit(features, labels, cancellationToken: Token);
        var classifier = start.Then(Classifiers.Logistic(0.1)).Fit(s_documents, labels, cancellationToken: Token);
        AssertSameBits(weighter.Weights.ToArray(), classifier.Weighter!.Weights.ToArray());
        Assert.Null(classifier.Scaler);
        AssertSameBits(logistic.PredictProbabilities(rows), classifier.PredictProbabilities(queries));
        AssertSameBits(logistic.PredictLogOdds(rows), classifier.PredictLogOdds(queries));
        AssertSameBits(logistic.PredictLabels(rows), classifier.PredictLabels(queries));
    }

    [Fact]
    public void APipelineWithoutTheStepHasNoWeights()
    {
        var start = TextPipeline.Start(Transforms.CountWords());
        Assert.Null(start.Then(Regressors.SparseRidge(1)).Fit(s_colors, [1, 2, 3], cancellationToken: Token).Weighter);
        Assert.Null(start.Then(Classifiers.Logistic(1)).Fit(s_colors, [1, 0, 1], cancellationToken: Token).Weighter);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void EachFoldLearnsItsWeightsFromItsTrainingDocuments(int workers)
    {
        double[] labels = [.. s_targets.Select(target => target > 5 ? 1.0 : 0)];
        var counter = Transforms.CountWords(2);
        var plan = TextPipeline.Start(counter).Then(Transforms.WeightWords()).Then(Classifiers.Logistic(0.1));
        var scores = new ValidationScores(ValidationScore.LogLoss) { KeepModels = true };
        var report = Validation.CrossValidate(plan, scores, s_documents, labels, Splits.KFold(4),
            new() { Seed = 42, MaxDegreeOfParallelism = workers }, Token);
        var all = Transforms.WeightWords().Fit(counter.Fit(s_documents).Transform(s_documents)).Weights.ToArray();
        for (var fold = 0; fold < 4; fold++)
        {
            int[] training = [.. Enumerable.Range(0, s_documents.Length).Where(row => report.FoldAssignments[row] != fold)];
            int[] heldOut = [.. Enumerable.Range(0, s_documents.Length).Where(row => report.FoldAssignments[row] == fold)];
            var direct = plan.Fit(Documents(training), [.. training.Select(row => labels[row])], cancellationToken: Token);
            var fitted = report.FoldModels[fold];
            Assert.Equal(direct.WordCounter.Words, fitted.WordCounter.Words);
            AssertSameBits(direct.Weighter!.Weights.ToArray(), fitted.Weighter!.Weights.ToArray());
            Assert.NotEqual(all, fitted.Weighter.Weights.ToArray());
            AssertSameBits(direct.PredictProbabilities(Documents(heldOut)), [.. heldOut.Select(row => report.Predictions[row])]);
        }

        static string[] Documents(int[] rows) => [.. rows.Select(row => s_documents[row])];
    }

    [Fact]
    public void AThresholdSearchFitsTheWeightsAgainOnEveryDocument()
    {
        double[] labels = [.. s_targets.Select(target => target > 5 ? 1.0 : 0)];
        var plan = TextPipeline.Start(Transforms.CountWords()).Then(Transforms.WeightWords()).Then(Classifiers.Logistic(0.1));
        var search = new ThresholdSearch(ValidationScore.Accuracy(new LabelRule(1, 0)));
        var choice = Validation.SelectThreshold(plan, s_documents, labels, Splits.KFold(4), search, cancellationToken: Token);
        var expected = plan.Fit(s_documents, labels, cancellationToken: Token);
        AssertSameBits(expected.Weighter!.Weights.ToArray(), choice.ProbabilityModel.Weighter!.Weights.ToArray());
        AssertSameBits(expected.PredictProbabilities(s_documents), choice.ProbabilityModel.PredictProbabilities(s_documents));
    }

    [Fact]
    public void AStoredZeroIsNotAnOccurrence()
    {
        // Column 0 is in one of two documents, with or without an entry for the zero in the other.
        var stored = SparseMatrix.FromCompressedRows<double>(2, 2, [0, 2, 4], [0, 1, 0, 1], [3, 1, 0, 1]);
        var absent = SparseMatrix.FromCompressedRows<double>(2, 2, [0, 2, 3], [0, 1, 1], [3, 1, 1]);
        var weighter = Transforms.WeightWords().Fit(stored);
        AssertSameBits(Transforms.WeightWords().Fit(absent).Weights.ToArray(), weighter.Weights.ToArray());
        var weighted = weighter.Transform(stored);
        Assert.Equal(4, weighted.StoredCount);
        Assert.Equal([0, 1], Row(weighted, 1));
        AssertSameBits(Row(weighter.Transform(absent), 0), Row(weighted, 0));

        // A row of stored zeros stays zero, as an empty row does.
        var zeros = SparseMatrix.FromCompressedRows<double>(1, 2, [0, 2], [0, 1], [0, -0.0]);
        Assert.Equal([0, 0], Row(weighter.Transform(zeros), 0));
    }

    [Fact]
    public void TheLargestCountsStayFinite()
    {
        var counts = SparseMatrix.FromCompressedRows<double>(2, 2, [0, 2, 3], [0, 1, 0], [double.MaxValue, 1, double.MaxValue]);
        var weighted = Transforms.WeightWords().Fit(counts).Transform(counts);
        Assert.Equal(1, weighted[1, 0]);
        Assert.Equal(1, Length(Row(weighted, 0)), 1e-15);

        // The weights are 1 and ln(3/2) + 1, and the largest double is e to the power 709.782712893384.
        Assert.Equal(1.4054651081081644 / 710.782712893384, weighted[0, 1] / weighted[0, 0], 1e-15);
    }

    [Fact]
    public void ValuesThatAreNotCountsAreRefused()
    {
        var counts = Transforms.CountWords().Fit(s_colors).Transform(s_colors);
        var weighter = Transforms.WeightWords().Fit(counts);
        foreach (var value in new[] { 0.5, 1.5, -1, double.NaN, double.PositiveInfinity, double.Epsilon })
        {
            var features = SparseMatrix.FromCoordinates<double>(2, 3, [0, 1], [0, 2], [1, value]);
            foreach (var use in new Action[] { () => Transforms.WeightWords().Fit(features), () => weighter.Transform(features) })
            {
                var error = Assert.Throws<ArgumentException>("counts", use);
                Assert.Contains("row 1, column 2", error.Message, StringComparison.Ordinal);
            }
        }

        // Counts that a column scaler changed are no longer counts.
        var scaled = Transforms.ScaleSparse().Fit(counts).Transform(counts);
        Assert.Throws<ArgumentException>("counts", () => Transforms.WeightWords().Fit(scaled));
    }

    [Fact]
    public void BadArgumentsAreRefused()
    {
        var weighter = Fit(s_colors).Weighter;
        Assert.Throws<ArgumentNullException>("counts", () => Transforms.WeightWords().Fit(null!));
        Assert.Throws<ArgumentNullException>("counts", () => weighter.Transform(null!));
        Assert.Throws<ArgumentException>("counts",
            () => Transforms.WeightWords().Fit(SparseMatrix.FromCompressedRows<double>(0, 1, [0], [], [])));
        Assert.Throws<ArgumentException>("counts",
            () => Transforms.WeightWords().Fit(SparseMatrix.FromCompressedRows<double>(1, 0, [0, 0], [], [])));
        var error = Assert.Throws<ArgumentException>("counts",
            () => weighter.Transform(SparseMatrix.FromCompressedRows<double>(1, 2, [0, 1], [0], [1])));
        Assert.Contains('3', error.Message);

        var start = TextPipeline.Start(Transforms.CountWords());
        Assert.Throws<ArgumentNullException>("transform", () => start.Then((WordWeighter)null!));
        var weights = start.Then(Transforms.WeightWords());
        var scales = start.Then(Transforms.ScaleSparse());
        Assert.Contains("weights", Assert.Throws<InvalidOperationException>(() => weights.Then(Transforms.WeightWords())).Message,
            StringComparison.Ordinal);
        Assert.Contains("weights", Assert.Throws<InvalidOperationException>(() => weights.Then(Transforms.ScaleSparse())).Message,
            StringComparison.Ordinal);
        Assert.Contains("scales", Assert.Throws<InvalidOperationException>(() => scales.Then(Transforms.WeightWords())).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ACanceledFitStopsBeforeTheModel()
    {
        // The last document cancels, so only a check after the counting can stop the fit.
        using var source = new CancellationTokenSource();
        var plan = TextPipeline.Start(Transforms.CountWords()).Then(Transforms.WeightWords()).Then(new UnusedRegressor());
        Assert.Throws<OperationCanceledException>(
            () => plan.Fit(new CancelingDocuments(source), [1, 2, 3], cancellationToken: source.Token));
    }

    [Fact]
    public void APipelineWithWeightsRefusesToSave()
    {
        var start = TextPipeline.Start(Transforms.CountWords()).Then(Transforms.WeightWords());
        var regression = start.Then(Regressors.SparseRidge(1)).Fit(s_colors, [1, 2, 3], cancellationToken: Token);
        var plan = start.Then(Classifiers.Logistic(1));
        var classifier = plan.Fit(s_colors, [1, 0, 1], cancellationToken: Token);
        var choice = Validation.SelectThreshold(plan, [.. s_colors, .. s_colors], [1, 0, 1, 0, 1, 0],
            Splits.KFold(2, shuffle: false), new ThresholdSearch(ValidationScore.Accuracy(new LabelRule(1, 0))),
            cancellationToken: Token);
        using var stream = new MemoryStream();
        foreach (var save in new Action[]
            { () => regression.Save(stream), () => classifier.Save(stream), () => choice.Save(stream) })
        {
            var error = Assert.Throws<NotSupportedException>(save);
            Assert.Contains(nameof(WordWeighter), error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }

        Assert.Throws<ArgumentNullException>("destination", () => regression.Save(null!));
        Assert.Throws<ArgumentNullException>("destination", () => classifier.Save(null!));
    }

    private static (FittedWordCounter Counter, FittedWordWeighter Weighter) Fit(string[] documents)
    {
        var counter = Transforms.CountWords().Fit(documents);
        return (counter, Transforms.WeightWords().Fit(counter.Transform(documents)));
    }

    private static double Length(double[] row) => Math.Sqrt(row.Sum(value => value * value));

    private static double[] Row(SparseMatrix<double> matrix, int row) =>
        [.. Enumerable.Range(0, matrix.ColumnCount).Select(column => matrix[row, column])];

    private sealed class UnusedRegressor : ISparseRegressor<SparseRidgeRegressionModel>
    {
        public SparseRidgeRegressionModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets,
            FitOptions? options = null, CancellationToken cancellationToken = default)
        {
            Assert.Fail("The fit went on after the cancellation.");
            return null!;
        }
    }

    private sealed class CancelingDocuments(CancellationTokenSource source) : IReadOnlyList<string>
    {
        public int Count => s_colors.Length;

        public string this[int index] => s_colors[index];

        public IEnumerator<string> GetEnumerator()
        {
            foreach (var document in s_colors)
            {
                yield return document;
            }

            source.Cancel();
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
