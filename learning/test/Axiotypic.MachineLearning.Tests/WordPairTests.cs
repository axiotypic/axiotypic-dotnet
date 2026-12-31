// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

public sealed class WordPairTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("word_counts.json");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EachPairOfAdjacentWordsGetsAColumn()
    {
        var plan = Transforms.CountWordsAndPairs(minDocuments: 1);
        var counter = plan.Fit(["red blue red"]);
        Assert.Equal((1, true, true), (plan.MinDocuments, plan.IncludesPairs, counter.IncludesPairs));
        Assert.Equal(["blue", "blue red", "red", "red blue"], counter.Words);
        Assert.Equal(4, counter.FeatureCount);
        Assert.Equal([1, 1, 2, 1], Row(counter.Transform(["red blue red"]), 0));

        // Without pairs, the same document has two columns.
        var words = Transforms.CountWords().Fit(["red blue red"]);
        Assert.False(Transforms.CountWords().IncludesPairs || words.IncludesPairs);
        Assert.Equal(["blue", "red"], words.Words);
    }

    [Fact]
    public void NoPairJoinsTwoDocuments()
    {
        string[] apart = ["red", "blue", "", "red"];
        Assert.Equal(["blue", "red"], Transforms.CountWordsAndPairs(1).Fit(apart).Words);

        var counter = Transforms.CountWordsAndPairs(1).Fit(["red blue"]);
        Assert.Equal(["blue", "red", "red blue"], counter.Words);
        var counts = counter.Transform([.. apart, "red blue"]);
        Assert.Equal([0, 1, 0], Row(counts, 0));
        Assert.Equal([1, 0, 0], Row(counts, 1));
        Assert.Equal(new double[3], Row(counts, 2));
        Assert.Equal([0, 1, 0], Row(counts, 3));
        Assert.Equal([1, 1, 1], Row(counts, 4));
    }

    [Theory]
    // Punctuation separates words and does not separate the words of a pair.
    [InlineData("Don't stop. Stop!", "don=1", "don t=1", "stop=2", "stop stop=1", "t=1", "t stop=1")]
    // A word can follow itself, and each place counts.
    [InlineData("a a a a", "a=4", "a a=3")]
    // The order of the words matters.
    [InlineData("a b a b", "a=2", "a b=2", "b=2", "b a=1")]
    // Equal letters give equal pairs, whatever their case and encoding.
    [InlineData("CAF\u00c9 noir, cafe\u0301\nNOIR", "caf\u00e9=2", "caf\u00e9 noir=2", "noir=2", "noir caf\u00e9=1")]
    // A pair of a short word comes before a longer word that starts with it.
    [InlineData("a b ab", "a=1", "a b=1", "ab=1", "b=1", "b ab=1")]
    // UTF-16 puts a letter that takes two chars before U+FB01.
    [InlineData("\ufb01 \U00010400", "\U00010428=1", "\ufb01=1", "\ufb01 \U00010428=1")]
    // Half of a pair of surrogates ends a word, like punctuation.
    [InlineData("a\ud801b", "a=1", "a b=1", "b=1")]
    [InlineData("one", "one=1")]
    public void CountsMatchThoseMadeByHand(string text, params string[] expected)
    {
        var counter = Transforms.CountWordsAndPairs(1).Fit([text]);
        var counts = Row(counter.Transform([text]), 0);
        Assert.Equal(expected, counter.Words.Zip(counts, (word, count) => $"{word}={count}"));
    }

    [Fact]
    public void AnUnknownWordKeepsItsNeighborsApart()
    {
        var counter = Transforms.CountWordsAndPairs(1).Fit(["red blue"]);
        var counts = counter.Transform(["red green blue", "green red blue green", "red, BLUE"]);
        Assert.Equal([1, 1, 0], Row(counts, 0));
        Assert.Equal([1, 1, 1], Row(counts, 1));
        Assert.Equal([1, 1, 1], Row(counts, 2));
    }

    [Fact]
    public void AnUnknownWordCanChangeAPrediction()
    {
        // Both documents have one "red" and one "blue", so only the pairs have slopes: 1/4 and -1/4 around a mean of 1/2.
        var model = TextPipeline.Start(Transforms.CountWordsAndPairs(1)).Then(Regressors.SparseRidge(1))
            .Fit(["red blue", "blue red"], [1, 0], cancellationToken: Token);
        string[] documents = ["red blue", "red green blue"];
        var predictions = model.Predict(documents);
        Assert.Equal(0.75, predictions[0], 1e-6);
        Assert.Equal(0.5, predictions[1], 1e-6);

        var destination = new double[2];
        model.PredictInto(documents, destination);
        Assert.Equal(predictions, destination);
    }

    [Fact]
    public void RarePairsAreLeftOut()
    {
        // The first document has "a b" twice, which is still one document. Two documents have "b c".
        string[] documents = ["a b a b c", "b c", "a"];
        var counter = Transforms.CountWordsAndPairs(minDocuments: 2).Fit(documents);
        Assert.Equal(["a", "b", "b c", "c"], counter.Words);
        Assert.Equal([2, 2, 1, 1], Row(counter.Transform(documents), 0));

        // The words can be common enough when no pair is.
        counter = Transforms.CountWordsAndPairs(2).Fit(["a b", "b a"]);
        Assert.Equal(["a", "b"], counter.Words);
        Assert.True(counter.IncludesPairs);
        Assert.Equal([1, 1], Row(counter.Transform(["a b"]), 0));
    }

    [Fact]
    public void TheOrderOfTheDocumentsDoesNotChangeTheColumns()
    {
        string[] documents = [.. Strings("documents")];
        var words = Transforms.CountWordsAndPairs(2).Fit(documents).Words;
        Array.Reverse(documents);
        Assert.Equal(words, Transforms.CountWordsAndPairs(2).Fit(documents).Words);
    }

    [Fact]
    public void ThePairsAndCountsMatchScikitLearn()
    {
        string[] documents = [.. Strings("documents")];
        var counter = Transforms.CountWordsAndPairs(2).Fit(documents);
        Assert.Equal(Strings("words_and_pairs"), counter.Words);

        var counts = counter.Transform(documents);
        var expected = s_reference.GetProperty("pair_counts").EnumerateArray().ToArray();
        Assert.Equal(expected.Length, counts.RowCount);
        for (var row = 0; row < expected.Length; row++)
        {
            var actual = counts.RowColumns(row).ToArray().Zip(counts.RowValues(row).ToArray(),
                (column, count) => (counter.Words[column], count));
            Assert.Equal(expected[row].EnumerateObject().Select(word => (word.Name, word.Value.GetDouble())).ToHashSet(),
                actual.ToHashSet());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APipelineGivesTheSameBitsAsItsSteps(bool scale)
    {
        string[] documents = [.. Strings("documents")];
        var targets = ReferenceFile.Doubles(s_reference.GetProperty("targets"));
        var start = TextPipeline.Start(Transforms.CountWordsAndPairs(2));
        var plan = (scale ? start.Then(Transforms.ScaleSparse()) : start).Then(Regressors.SparseRidge(0.7));
        var model = plan.Fit(documents, targets, cancellationToken: Token);

        var counter = Transforms.CountWordsAndPairs(2).Fit(documents);
        var counts = counter.Transform(documents);
        var scaler = scale ? Transforms.ScaleSparse().Fit(counts) : null;
        var ridge = Regressors.SparseRidge(0.7).Fit(scaler?.Transform(counts) ?? counts, targets, cancellationToken: Token);
        Assert.Equal(counter.Words, model.WordCounter.Words);
        Assert.True(model.WordCounter.IncludesPairs);
        Assert.Equal(ridge.Slopes.ToArray(), model.Model.Slopes.ToArray());
        Assert.Equal(ridge.Predict(scaler?.Transform(counts) ?? counts), model.Predict(documents));
    }

    [Fact]
    public void PairsSeparateDocumentsWithTheSameWords()
    {
        // Each room has two notes with the same words in another order and opposite labels. A fold holds out both. Only the
        // notes of a room have its name, so no training document has the pair "the oak" when a fold holds out that room.
        string[] rooms = ["ash", "elm", "fir", "fig", "ivy", "oak", "pine", "yew"];
        string[] documents = [.. rooms.SelectMany(room => new[] { $"the {room} cheap not quiet", $"the {room} quiet not cheap" })];
        double[] labels = [.. rooms.SelectMany(_ => new[] { 1.0, 0 })];
        var split = Splits.GroupKFold(4, [.. rooms.SelectMany((_, room) => new[] { room, room })]);
        var rule = new LabelRule(1, 0);
        var scores = new ValidationScores(ValidationScore.LogLoss, ValidationScore.Accuracy(rule)) { KeepModels = true };

        // Equal probabilities for opposite labels are right once in each room, and cost at least ln 2 for each note.
        var words = Validate(Transforms.CountWords(2), workers: 1);
        Assert.All(Enumerable.Range(0, rooms.Length),
            room => Assert.Equal(words.Predictions[2 * room], words.Predictions[2 * room + 1]));
        Assert.Equal(0.5, words.Metrics[1].PooledScore.Value);
        Assert.True(words.PooledScore >= Math.Log(2) - 1e-12);

        // The notes of the other rooms have the same pairs in the same order, so every decision is right.
        var pairs = Validate(Transforms.CountWordsAndPairs(2), workers: 1);
        Assert.Equal(1, pairs.Metrics[1].PooledScore.Value);
        Assert.Equal(pairs.Predictions, Validate(Transforms.CountWordsAndPairs(2), workers: 3).Predictions);
        for (var row = 0; row < documents.Length; row++)
        {
            var pair = $"the {rooms[row / 2]}";
            Assert.All(pairs.FoldModels.Index(), fold =>
                Assert.Equal(fold.Index != pairs.FoldAssignments[row], fold.Item.WordCounter.Words.Contains(pair)));
        }

        CrossValidationResult<FittedTextClassificationPipeline<LogisticClassificationModel>> Validate(WordCounter counter,
            int workers) => Validation.CrossValidate(TextPipeline.Start(counter).Then(Classifiers.Logistic(1, rule)), scores,
                documents, labels, split, new() { Seed = 7, MaxDegreeOfParallelism = workers }, Token);
    }

    [Fact]
    public void APipelineWithPairsRefusesToSave()
    {
        var start = TextPipeline.Start(Transforms.CountWordsAndPairs(1));
        string[] documents = ["red blue", "blue"];
        var regression = start.Then(Regressors.SparseRidge(1)).Fit(documents, [1, 2], cancellationToken: Token);
        var classifier = start.Then(Classifiers.Logistic(1)).Fit(documents, [1, 0], cancellationToken: Token);
        using var stream = new MemoryStream();
        foreach (var save in new Action[] { () => regression.Save(stream), () => classifier.Save(stream) })
        {
            var error = Assert.Throws<NotSupportedException>(save);
            Assert.Contains("pairs", error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }
    }

    [Fact]
    public void BadArgumentsAreRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>("minDocuments", () => Transforms.CountWordsAndPairs(0));
        Assert.Throws<ArgumentNullException>("documents", () => Transforms.CountWordsAndPairs(1).Fit(null!));
        var error = Assert.Throws<ArgumentException>("documents", () => Transforms.CountWordsAndPairs(1).Fit(["a b", null!]));
        Assert.Contains("Document 1", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<ArgumentException>("documents", () => Transforms.CountWordsAndPairs(1).Fit(["", "?!"]));
        Assert.Contains("no words", error.Message, StringComparison.Ordinal);
        error = Assert.Throws<ArgumentException>("documents", () => Transforms.CountWordsAndPairs(2).Fit(["a b", "c d"]));
        Assert.Contains("2 documents", error.Message, StringComparison.Ordinal);

        var counter = Transforms.CountWordsAndPairs(1).Fit(["a b"]);
        error = Assert.Throws<ArgumentException>("documents", () => counter.Transform(["a b", null!]));
        Assert.Contains("Document 1", error.Message, StringComparison.Ordinal);
    }

    private static IEnumerable<string> Strings(string name) =>
        s_reference.GetProperty(name).EnumerateArray().Select(item => item.GetString()!);

    private static double[] Row(SparseMatrix<double> matrix, int row) =>
        [.. Enumerable.Range(0, matrix.ColumnCount).Select(column => matrix[row, column])];
}
