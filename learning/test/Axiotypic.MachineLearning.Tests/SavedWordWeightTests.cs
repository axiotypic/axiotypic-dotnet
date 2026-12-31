// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning;

/// <summary>Covers version 3 of both text formats, which also weights the words. <see cref="SavedTextPipelineTests"/>,
/// <see cref="SavedTextClassifierTests"/> and <see cref="SavedWordPairTests"/> cover the older versions and the other steps,
/// which use the same code.</summary>
public sealed class SavedWordWeightTests
{
    // Version 3 of the formats, written out by hand. Every later version of the library must still read them.
    private const string RegressionStart =
        """{"format":"axiotypic.text-pipeline","version":3,"features":3,"elementType":"float64","steps":[""";

    private const string ClassifierStart =
        """{"format":"axiotypic.text-classifier","version":3,"features":3,"elementType":"float64","labelRule":""" +
        """{"positiveLabel":7,"negativeLabel":-1.5,"threshold":0.25,"tieIsPositive":false},"steps":[""";

    private const string WordsStep = """{"kind":"wordCounter","unicodeVersion":"18.0.0","words":["bird","café","the"]},""";

    private const string PairsStep =
        """{"kind":"wordAndPairCounter","unicodeVersion":"18.0.0","words":["café","café the","the"]},""";

    private const string WeighterStep = """{"kind":"wordWeighter","weights":{"array":"weights"}},""";
    private const string ScalerStep = """{"kind":"sparseScaler","scales":{"array":"scales"}},""";

    private const string RidgeStep =
        """{"kind":"sparseRidge","penalty":3,"intercept":2.5,"interceptExponent":0,"slopes":{"array":"slopes"}""" +
        ""","slopeExponent":0,"iterations":4,"errorBound":1E-09}]}""";

    private const string LogisticStep =
        """{"kind":"logistic","penalty":3,"centerLogOdds":0.5,"centers":{"array":"centers"},"slopes":{"array":"slopes"}""" +
        ""","iterations":4,"errorBound":1E-09}]}""";

    private const string ShareStep = """{"kind":"positiveShare","positiveShare":0.75,"logOdds":1.0986122886681098}]}""";

    private static readonly LabelRule s_rule = new(positiveLabel: 7, negativeLabel: -1.5, threshold: 0.25, tieIsPositive: false);

    // 3² + 4² = 5² and 3² + 12² + 4² = 13², so the rows below have simple values.
    private static readonly double[] s_weightValues = [3, 12, 4];
    private static readonly SavedArray s_weights = Vector("weights", s_weightValues);
    private static readonly SavedArray s_scales = Vector("scales", 2, 0.25, 0.5);
    private static readonly SavedArray s_slopes = Vector("slopes", 0.5, 4, -1);
    private static readonly SavedArray s_centers = Vector<double>("centers", 1, 0, -1);

    // The rows are (3, 0, 4) / 5, (3, 12, 4) / 13, (0, 0, 1) and zeros, with either counter.
    private static readonly string[] s_wordQueries = ["The bird!", "the CAFE\u0301 bird", "the the the", "unseen"];
    private static readonly string[] s_pairQueries = ["the café", "Café, the", "the the the", "unseen"];

    // 2.5 + (0.5 × 3 − 1 × 4) / 5, then 2.5 + (0.5 × 3 + 4 × 12 − 1 × 4) / 13, and so on
    private static readonly double[] s_predictions = [2, 6, 1.5, 2.5];

    // The same slopes with an intercept of 0.5 − 0.5 × 1 − 1 × 1
    private static readonly double[] s_logOdds = [-1.5, 2.5, -2, -1];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARegressionFileHasTheDocumentedText(bool pairs)
    {
        var expected = Wrap("none", RegressionStart + CounterStep(pairs) + WeighterStep + RidgeStep, [s_weights, s_slopes]);
        Assert.Equal(expected, Save(Regression(pairs).Save));
        var loaded = LoadRegression(expected);
        Assert.Equal(pairs, loaded.WordCounter.IncludesPairs);
        Assert.Equal(s_weightValues, loaded.Weighter!.Weights);
        Assert.Null(loaded.Scaler);
        AssertClose(s_predictions, loaded.Predict(Queries(pairs)));
        Assert.Equal(expected, Save(loaded.Save));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClassifierFileHasTheDocumentedText(bool pairs)
    {
        var start = ClassifierStart + CounterStep(pairs) + WeighterStep;
        var expected = Wrap("none", start + LogisticStep, [s_weights, s_centers, s_slopes]);
        Assert.Equal(expected, Save(Classifier(pairs).Save));
        var loaded = LoadClassifier(expected);
        Assert.Equal(pairs, loaded.WordCounter.IncludesPairs);
        Assert.Equal(s_weightValues, loaded.Weighter!.Weights);
        Assert.Null(loaded.Scaler);
        Assert.Equal(s_rule, loaded.LabelRule);
        AssertClose(s_logOdds, loaded.PredictLogOdds(Queries(pairs)));
        Assert.Equal(expected, Save(loaded.Save));

        expected = Wrap("none", start + ShareStep, [s_weights]);
        Assert.Equal(expected, Save(new FittedTextClassificationPipeline<PositiveShareClassificationModel>(Counter(pairs), null,
            new(3, s_rule, 0.75, 1.0986122886681098), new(s_weightValues)).Save));
        Assert.Equal(expected, Save(LoadClassifier(expected).Save));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    public void ALoadedPipelinePredictsTheSameBitsForManyScripts(int minDocuments, bool pairs)
    {
        var reference = ReferenceFile.Load("word_counts.json");
        string[] documents = [.. reference.GetProperty("documents").EnumerateArray().Select(item => item.GetString()!)];
        var targets = ReferenceFile.Doubles(reference.GetProperty("targets"));
        string[] queries = [.. documents, "", "zzz unseen", "STRASSE the ΟΔΟΣ", string.Join(' ', documents)];
        var start = TextPipeline.Start(pairs ? Transforms.CountWordsAndPairs(minDocuments) : Transforms.CountWords(minDocuments))
            .Then(Transforms.WeightWords());

        var ridge = start.Then(Regressors.SparseRidge(0.3)).Fit(documents, targets, cancellationToken: Token);
        var bytes = Save(ridge.Save);
        Assert.Equal(3, VersionOf(bytes));
        var loaded = LoadRegression(bytes);
        AssertSameBits(ridge.Weighter!.Weights.ToArray(), loaded.Weighter!.Weights.ToArray());
        AssertSameBits(ridge.Predict(queries), loaded.Predict(queries));
        Assert.Equal(bytes, Save(loaded.Save));

        double[] labels = [.. targets.Select(value => value > 5 ? 1.0 : 0)];
        var logistic = start.Then(Classifiers.Logistic(0.1)).Fit(documents, labels, cancellationToken: Token);
        bytes = Save(logistic.Save);
        Assert.Equal(3, VersionOf(bytes));
        var classifier = LoadClassifier(bytes);
        AssertSameBits(logistic.Weighter!.Weights.ToArray(), classifier.Weighter!.Weights.ToArray());
        AssertSameBits(logistic.PredictLogOdds(queries), classifier.PredictLogOdds(queries));
        AssertSameBits(logistic.PredictProbabilities(queries), classifier.PredictProbabilities(queries));
        Assert.Equal(bytes, Save(classifier.Save));
    }

    [Fact]
    public void APlanThatKeepsNoPairsStillGivesVersionThree()
    {
        string[] documents = ["red blue", "blue red"];
        var fitted = TextPipeline.Start(Transforms.CountWordsAndPairs(2)).Then(Transforms.WeightWords())
            .Then(Regressors.SparseRidge(1)).Fit(documents, [1, 2], cancellationToken: Token);
        Assert.Equal(["blue", "red"], fitted.WordCounter.Words);
        var bytes = Save(fitted.Save);
        Assert.Equal(3, VersionOf(bytes));
        Assert.True(LoadRegression(bytes).WordCounter.IncludesPairs);
    }

    [Fact]
    public void AChosenThresholdStaysWithTheWeights()
    {
        string[] documents = ["cheap seat", "quiet seat", "cheap", "quiet room"];
        double[] labels = [1, 0, 1, 0];
        var plan = TextPipeline.Start(Transforms.CountWords()).Then(Transforms.WeightWords())
            .Then(Classifiers.Logistic(0.1, new LabelRule(threshold: 1)));
        var selected = Validation.SelectThreshold(plan, documents, labels, Splits.FromAssignments([0, 0, 1, 1]),
            new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(), 1, 1)), cancellationToken: Token);
        var loaded = LoadClassifier(Save(selected.Save));
        Assert.Equal(selected.LabelRule, loaded.LabelRule);
        Assert.NotEqual(1, loaded.LabelRule.Threshold);
        Assert.Equal(4, loaded.Weighter!.FeatureCount);
        AssertSameBits(selected.ProbabilityModel.PredictProbabilities(documents), loaded.PredictProbabilities(documents));
    }

    [Fact]
    public void EveryWeightThatAFitCanGiveIsRead()
    {
        // A word in every document, and one in a single document of the largest possible number of them. The counter keeps
        // no word that is in none.
        var largest = Math.Log((1.0 + int.MaxValue) / 2) + 1;
        Assert.InRange(largest, 21.79, 21.80);
        var bytes = Wrap("none", RegressionStart + WordsStep + WeighterStep + RidgeStep, [Vector("weights", 1, largest, 1), s_slopes]);
        Assert.Equal([1, largest, 1], LoadRegression(bytes).Weighter!.Weights);

        foreach (var weight in new[] { Math.BitDecrement(1.0), Math.BitIncrement(largest), 22, 0, -3, 1e200, double.NaN, double.PositiveInfinity })
        {
            foreach (var load in Loads(3, WordsStep + WeighterStep, Vector("weights", 3, weight, 4)))
            {
                var error = Assert.Throws<FormatException>(load);
                Assert.StartsWith("InvalidValue. ", error.Message, StringComparison.Ordinal);
                Assert.Contains("steps[1].weights", error.Message, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void EachVersionHasItsOwnSteps()
    {
        // The older versions have no weights, and version 3 always has them.
        AssertFails("UnsupportedContent", 1, WordsStep + WeighterStep, s_weights);
        AssertFails("UnsupportedContent", 2, PairsStep + WeighterStep, s_weights);
        AssertFails("UnsupportedContent", 3, WordsStep);
        AssertFails("UnsupportedContent", 3, PairsStep);
        AssertFails("UnsupportedContent", 3, WordsStep + ScalerStep, s_scales);

        // Weights and scales together, in another order, and without words
        AssertFails("UnsupportedContent", 3, WordsStep + WeighterStep + ScalerStep, s_weights, s_scales);
        AssertFails("UnsupportedContent", 3, WeighterStep + WordsStep, s_weights);
        AssertFails("UnsupportedContent", 3, WeighterStep, s_weights);
        AssertFails("UnknownVersion", 4, WordsStep + WeighterStep, s_weights);

        // The formats for numerical features have no such step.
        var content = RegressionStart.Replace("text-pipeline\",\"version\":3", "sparse-pipeline\",\"version\":1", StringComparison.Ordinal);
        AssertWord("UnknownStep", () => SparsePipeline.Load<ISparseRegressionModel>(
            new MemoryStream(Wrap("none", content + WeighterStep + RidgeStep, [s_weights, s_slopes]))));
        content = ClassifierStart.Replace("text-classifier\",\"version\":3", "binary-classifier\",\"version\":1", StringComparison.Ordinal);
        AssertWord("UnknownStep", () => SparsePipeline.LoadClassifier<ISparseBinaryClassificationModel>(
            new MemoryStream(Wrap("none", content + WeighterStep + LogisticStep, [s_weights, s_centers, s_slopes]))));

        static void AssertFails(string word, int version, string steps, params SavedArray[] arrays) =>
            Assert.All(Loads(version, steps, arrays), load => AssertWord(word, load));
    }

    [Fact]
    public void AWrongFieldFails()
    {
        Assert.All(Loads(3, WordsStep + WeighterStep, Vector("weights", 3, 12)), load => Assert.Throws<FormatException>(load));
        var step = WeighterStep.Replace("\"weights\":", "\"documents\":9,\"weights\":", StringComparison.Ordinal);
        Assert.All(Loads(3, WordsStep + step, s_weights), load => AssertWord("UnknownField", load));
        Assert.All(Loads(3, WordsStep + """{"kind":"wordWeighter"},"""), load => AssertWord("MissingField", load));
    }

    [Fact]
    public void StepsOfDifferentSizesAreNotSaved()
    {
        var regression = new FittedTextPipeline<SparseRidgeRegressionModel>(Counter(pairs: false), null,
            Regression(pairs: false).Model, new([1, 2]));
        var classifier = new FittedTextClassificationPipeline<LogisticClassificationModel>(Counter(pairs: false), null,
            Classifier(pairs: false).Model, new([1, 2]));
        foreach (var save in new Action<Stream, SavedFileLimits?>[] { regression.Save, classifier.Save })
        {
            using var stream = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => save(stream, null));
            Assert.StartsWith("DimensionMismatch. ", error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
            Assert.Throws<ArgumentNullException>("destination", () => save(null!, null));
        }
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    public void ChangedNumbersGiveNoOtherException(ulong seed)
    {
        // Change random bytes of the arrays, then add a correct checksum.
        var random = new Philox(seed);
        byte[][] files = [Save(Regression(pairs: true).Save), Save(Classifier(pairs: false).Save)];
        var loads = 0;
        for (var round = 0; round < 2000; round++)
        {
            var bytes = files[round % 2].ToArray();
            var arrays = bytes.Length - 32 - ((2 + (round % 2)) * 3 * sizeof(double));
            Change(bytes, arrays, 1 + (round % 3), random);
            var error = round % 2 == 0
                ? Record.Exception(() => LoadRegression(bytes).Predict(s_pairQueries))
                : Record.Exception(() => LoadClassifier(bytes).PredictLabels(s_wordQueries));
            loads += error is null ? 1 : 0;
            Assert.True(error is null or OverflowException or FormatException, error?.ToString());
        }

        // Most changes to the low digits of a number are still valid.
        Assert.InRange(loads, 200, 1900);
    }

    // Both loads of a file with the given steps before the model
    private static Action[] Loads(int version, string steps, params SavedArray[] arrays)
    {
        var regression = Wrap("none", Start(RegressionStart) + steps + RidgeStep, [.. arrays, s_slopes]);
        var classifier = Wrap("none", Start(ClassifierStart) + steps + LogisticStep, [.. arrays, s_centers, s_slopes]);
        return [() => LoadRegression(regression), () => LoadClassifier(classifier)];

        string Start(string start) => start.Replace("\"version\":3", $"\"version\":{version}", StringComparison.Ordinal);
    }

    private static string CounterStep(bool pairs) => pairs ? PairsStep : WordsStep;

    private static string[] Queries(bool pairs) => pairs ? s_pairQueries : s_wordQueries;

    private static FittedWordCounter Counter(bool pairs) =>
        new(pairs ? ["café", "café the", "the"] : ["bird", "café", "the"], new(18, 0, 0), pairs);

    private static FittedTextPipeline<SparseRidgeRegressionModel> Regression(bool pairs) =>
        new(Counter(pairs), null, new(2.5, 0, [0.5, 4, -1], 0, 3, 4, 1e-9), new(s_weightValues));

    private static FittedTextClassificationPipeline<LogisticClassificationModel> Classifier(bool pairs) =>
        new(Counter(pairs), null, new(0.5, [1, 0, -1], [0.5, 4, -1], s_rule, 3, 4, 1e-9), new(s_weightValues));

    private static void AssertClose(double[] expected, double[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        Assert.All(expected.Zip(actual), pair => Assert.Equal(pair.First, pair.Second, 1e-14));
    }

    private static int VersionOf(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        return SavedFileInfo.Read(stream).Version;
    }

    private static byte[] Save(Action<Stream, SavedFileLimits?> save)
    {
        using var stream = new MemoryStream();
        save(stream, null);
        return stream.ToArray();
    }

    private static FittedTextPipeline<ISparseRegressionModel> LoadRegression(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return TextPipeline.Load<ISparseRegressionModel>(stream);
    }

    private static FittedTextClassificationPipeline<ISparseBinaryClassificationModel> LoadClassifier(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return TextPipeline.LoadClassifier<ISparseBinaryClassificationModel>(stream);
    }
}
