// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning;

public sealed class TextPipelineTests
{
    private static readonly string[] s_fruit =
        ["red apple", "green apple", "red pear", "green pear plum", "red plum", "fig apple"];

    private static readonly double[] s_fruitTargets = [1, 2, 3, 4, 6, 2.5];

    private static readonly JsonElement s_reference = ReferenceFile.Load("word_counts.json");

    private static readonly string[] s_documents =
        [.. s_reference.GetProperty("documents").EnumerateArray().Select(item => item.GetString()!)];

    private static readonly double[] s_targets = ReferenceFile.Doubles(s_reference.GetProperty("targets"));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APipelineGivesTheSameBitsAsItsSteps(bool scale)
    {
        var start = TextPipeline.Start(Transforms.CountWords(minDocuments: 3));
        var plan = (scale ? start.Then(Transforms.ScaleSparse()) : start).Then(Regressors.SparseRidge(0.7));
        var model = plan.Fit(s_documents, s_targets, cancellationToken: Token);

        var counter = Transforms.CountWords(3).Fit(s_documents);
        var counts = counter.Transform(s_documents);
        var scaler = scale ? Transforms.ScaleSparse().Fit(counts) : null;
        var ridge = Regressors.SparseRidge(0.7).Fit(scaler?.Transform(counts) ?? counts, s_targets, cancellationToken: Token);
        Assert.Equal(counter.Words, model.WordCounter.Words);
        Assert.Equal(scaler?.Scales.ToArray(), model.Scaler?.Scales.ToArray());
        AssertSameBits(ridge.Slopes.ToArray(), model.Model.Slopes.ToArray());

        string[] queries = ["The CAT sat", "", "nothing known", "cafe\u0301 dog dog"];
        var queryCounts = counter.Transform(queries);
        var expected = ridge.Predict(scaler?.Transform(queryCounts) ?? queryCounts);
        AssertSameBits(expected, model.Predict(queries));
        var destination = new double[4];
        model.PredictInto(queries, destination);
        AssertSameBits(expected, destination);
        Assert.Empty(model.Predict([]));

        // Without a known word, only the intercept is left.
        Assert.Equal(ridge.Intercept, expected[1]);
        Assert.Equal(ridge.Intercept, expected[2]);
        Assert.NotEqual(ridge.Intercept, expected[0]);
    }

    [Fact]
    public void AFoldChoosesItsWordsWithoutTheHeldOutDocuments()
    {
        // Without documents 0 and 3, two of the others contain apple, two contain red, and no word but these occurs
        // twice. Each document has one of the two, so the slopes are opposite and document 0, which has both, gets the
        // mean 3.375. Document 3 has neither, and the intercept is also 3.375.
        var split = Splits.FromAssignments([0, -1, -1, 0, -1, -1]);
        var plan = TextPipeline.Start(Transforms.CountWords(minDocuments: 2)).Then(Regressors.SparseRidge(penalty: 1));
        var report = Validation.CrossValidate(plan, s_fruit, s_fruitTargets, split, cancellationToken: Token);
        Assert.Equal(3.375, report.Predictions[0], 1e-7);
        Assert.Equal(3.375, report.Predictions[3], 1e-7);
        Assert.Equal(double.NaN, report.Predictions[1]);

        // Green, pear and plum occur twice in all six documents. A list made from those gives other predictions.
        var all = Transforms.CountWords(2).Fit(s_fruit);
        Assert.Equal(["apple", "green", "pear", "plum", "red"], all.Words);
        var leaky = Validation.CrossValidate(Regressors.SparseRidge(1), all.Transform(s_fruit), s_fruitTargets, split, Token);
        var expected = ReferenceFile.Doubles(s_reference.GetProperty("fruit_from_all_documents"));
        Assert.Equal(expected[0], leaky.Predictions[0], 1e-7);
        Assert.Equal(expected[1], leaky.Predictions[3], 1e-7);
        Assert.True(Math.Abs(expected[0] - 3.375) > 0.05 && Math.Abs(expected[1] - 3.375) > 0.05);
    }

    [Fact]
    public void HeldOutPredictionsMatchScikitLearn()
    {
        var plan = TextPipeline.Start(Transforms.CountWords(s_reference.GetProperty("min_documents").GetInt32()))
            .Then(Regressors.SparseRidge(1, tolerance: 1e-12));
        var split = Splits.KFold(s_reference.GetProperty("folds").GetInt32(), shuffle: false);
        var report = Validation.CrossValidate(plan, s_documents, s_targets, split, Metrics.MeanAbsoluteError,
            cancellationToken: Token);
        var expected = ReferenceFile.Doubles(s_reference.GetProperty("held_out"));
        Assert.All(expected.Zip(report.Predictions), pair => Assert.Equal(pair.First, pair.Second, 1e-9));
        Assert.Equal(Metrics.MeanAbsoluteError(s_targets, expected), report.PooledScore, 1e-9);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void EachFoldIsAFitToItsTrainingDocuments(int workers)
    {
        var plan = TextPipeline.Start(Transforms.CountWords(2)).Then(Transforms.ScaleSparse())
            .Then(Regressors.SparseRidge(1));
        var report = Validation.CrossValidate(plan, s_documents, s_targets, Splits.KFold(4),
            new() { Seed = 42, MaxDegreeOfParallelism = workers }, Token);

        // The kind of features does not change the folds.
        Assert.Equal(42UL, report.Seed);
        var counts = Transforms.CountWords().Fit(s_documents).Transform(s_documents);
        var other = Validation.CrossValidate(Regressors.SparseRidge(1), counts, s_targets, Splits.KFold(4),
            new FitOptions { Seed = 42 }, Token);
        Assert.Equal(other.FoldAssignments, report.FoldAssignments);

        for (var fold = 0; fold < 4; fold++)
        {
            int[] training = [.. Enumerable.Range(0, s_documents.Length).Where(row => report.FoldAssignments[row] != fold)];
            int[] heldOut = [.. Enumerable.Range(0, s_documents.Length).Where(row => report.FoldAssignments[row] == fold)];
            var model = plan.Fit(Documents(training), [.. training.Select(row => s_targets[row])], cancellationToken: Token);
            var predictions = model.Predict(Documents(heldOut));
            AssertSameBits(predictions, [.. heldOut.Select(row => report.Predictions[row])]);
            Assert.Equal(Metrics.RootMeanSquaredError([.. heldOut.Select(row => s_targets[row])], predictions),
                report.FoldScores[fold]);
        }

        static string[] Documents(int[] rows) => [.. rows.Select(row => s_documents[row])];
    }

    [Fact]
    public void AFoldWithNoWordsFails()
    {
        var plan = TextPipeline.Start(Transforms.CountWords(2)).Then(Regressors.SparseRidge(1));
        var error = Assert.Throws<ArgumentException>("documents", () => Validation.CrossValidate(plan, ["a b", "a", "b"],
            [1, 2, 3], Splits.KFold(3, shuffle: false), cancellationToken: Token));
        Assert.Contains("No word occurs in 2 documents", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void BadArgumentsAreRefused()
    {
        Assert.Throws<ArgumentNullException>("transform", () => TextPipeline.Start(null!));
        var start = TextPipeline.Start(Transforms.CountWords());
        Assert.Throws<ArgumentNullException>("transform", () => start.Then((SparseScaler)null!));
        Assert.Throws<ArgumentNullException>("regressor", () => start.Then((ISparseRegressor<ISparseRegressionModel>)null!));
        Assert.Throws<InvalidOperationException>(() => start.Then(Transforms.ScaleSparse()).Then(Transforms.ScaleSparse()));

        var plan = start.Then(Regressors.SparseRidge(1));
        CheckData((documents, targets) => plan.Fit(documents, targets, cancellationToken: Token));
        CheckData((documents, targets) =>
            Validation.CrossValidate(plan, documents, targets, Splits.KFold(2), cancellationToken: Token));
        Assert.Throws<ArgumentException>("split",
            () => Validation.CrossValidate(plan, s_fruit, s_fruitTargets, Splits.KFold(7), cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("targets",
            () => Validation.CrossValidate(plan, s_fruit, null!, Splits.KFold(2), cancellationToken: Token));

        var model = plan.Fit(s_fruit, s_fruitTargets, cancellationToken: Token);
        Assert.Throws<ArgumentNullException>("documents", () => model.Predict(null!));
        Assert.Throws<ArgumentNullException>("documents", () => model.PredictInto(null!, new double[1]));
        Assert.Throws<ArgumentException>("documents", () => model.Predict(["a", null!]));
        Assert.Throws<ArgumentException>("destination", () => model.PredictInto(["a"], new double[2]));

        static void CheckData(Action<string[], double[]> run)
        {
            Assert.Throws<ArgumentNullException>("documents", () => run(null!, [1]));
            Assert.Throws<ArgumentException>("documents", () => run([], []));
            Assert.Throws<ArgumentException>("targets", () => run(["a", "b"], [1]));
            var error = Assert.Throws<ArgumentException>("targets", () => run(["a", "b"], [1, double.NaN]));
            Assert.Contains("row 1", error.Message, StringComparison.Ordinal);
            error = Assert.Throws<ArgumentException>("documents", () => run(["a", null!], [1, 2]));
            Assert.Contains("Document 1", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ACanceledRunStops()
    {
        var plan = TextPipeline.Start(Transforms.CountWords()).Then(Regressors.SparseRidge(1));
        using var source = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(
            () => plan.Fit(new CancelingDocuments(source), s_fruitTargets, cancellationToken: source.Token));
        Assert.Throws<OperationCanceledException>(
            () => Validation.CrossValidate(plan, s_fruit, s_fruitTargets, Splits.KFold(2), cancellationToken: source.Token));
    }

    // Cancels after the first document, so only a check between documents can stop the fit before the end.
    private sealed class CancelingDocuments(CancellationTokenSource source) : IReadOnlyList<string>
    {
        public int Count => s_fruit.Length;

        public string this[int index] => s_fruit[index];

        public IEnumerator<string> GetEnumerator()
        {
            yield return s_fruit[0];
            source.Cancel();
            yield return s_fruit[1];
            Assert.Fail("The fit read another document after the cancellation.");
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
