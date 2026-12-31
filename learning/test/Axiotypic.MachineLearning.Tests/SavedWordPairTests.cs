// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Text.Json.Nodes;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning;

/// <summary>Covers version 2 of both text formats, which also counts pairs of words. <see cref="SavedTextPipelineTests"/> and
/// <see cref="SavedTextClassifierTests"/> cover version 1 and the steps after the words, which use the same code.</summary>
public sealed class SavedWordPairTests
{
    // Version 2 of the formats, written out by hand. Every later version of the library must still read them.
    private const string RegressionStart =
        """{"format":"axiotypic.text-pipeline","version":2,"features":3,"elementType":"float64","steps":[""";

    private const string ClassifierStart =
        """{"format":"axiotypic.text-classifier","version":2,"features":3,"elementType":"float64","labelRule":""" +
        """{"positiveLabel":7,"negativeLabel":-1.5,"threshold":0.25,"tieIsPositive":false},"steps":[""";

    private const string PairsStep =
        """{"kind":"wordAndPairCounter","unicodeVersion":"18.0.0","words":["café","café the","the"]},""";

    private const string ScalerStep = """{"kind":"sparseScaler","scales":{"array":"scales"}},""";

    private const string RidgeStep =
        """{"kind":"sparseRidge","penalty":3,"intercept":2.5,"interceptExponent":0,"slopes":{"array":"slopes"}""" +
        ""","slopeExponent":0,"iterations":4,"errorBound":1E-09}]}""";

    private const string LogisticStep =
        """{"kind":"logistic","penalty":3,"centerLogOdds":0.5,"centers":{"array":"centers"},"slopes":{"array":"slopes"}""" +
        ""","iterations":4,"errorBound":1E-09}]}""";

    private const string ShareStep = """{"kind":"positiveShare","positiveShare":0.75,"logOdds":1.0986122886681098}]}""";

    private static readonly LabelRule s_rule = new(positiveLabel: 7, negativeLabel: -1.5, threshold: 0.25, tieIsPositive: false);
    private static readonly SavedArray s_scales = Vector("scales", 2, 0.25, 0.5);
    private static readonly SavedArray s_slopes = Vector("slopes", 0.5, 4, -1);
    private static readonly SavedArray s_centers = Vector<double>("centers", 1, 0, -1);

    // The rows of counts are (1, 1, 2), (1, 0, 1) twice, and (0, 0, 0). An unknown word stands between the two in the third.
    private static readonly string[] s_queries = ["The CAFE\u0301, the bird", "the café", "Café bird the", ""];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void ARegressionFileHasTheDocumentedText()
    {
        var expected = Wrap("none", RegressionStart + PairsStep + RidgeStep, [s_slopes]);
        Assert.Equal(expected, Save(Regression(scale: false).Save));
        var loaded = LoadRegression(expected);
        Assert.Equal(["café", "café the", "the"], loaded.WordCounter.Words);
        Assert.True(loaded.WordCounter.IncludesPairs);
        Assert.Null(loaded.Scaler);

        // 2.5 + 0.5 × 1 + 4 × 1 − 1 × 2, and so on
        Assert.Equal([5, 2, 2, 2.5], loaded.Predict(s_queries));
        Assert.Equal(expected, Save(loaded.Save));

        expected = Wrap("none", RegressionStart + PairsStep + ScalerStep + RidgeStep, [s_scales, s_slopes]);
        Assert.Equal(expected, Save(Regression(scale: true).Save));
        loaded = LoadRegression(expected);
        Assert.Equal([2, 0.25, 0.5], loaded.Scaler!.Scales);

        // 2.5 + 0.5 × 1 / 2 + 4 × 1 / 0.25 − 1 × 2 / 0.5, and so on
        Assert.Equal([14.75, 0.75, 0.75, 2.5], loaded.Predict(s_queries));
        Assert.Equal(expected, Save(loaded.Save));
    }

    [Fact]
    public void AClassifierFileHasTheDocumentedText()
    {
        var expected = Wrap("none", ClassifierStart + PairsStep + LogisticStep, [s_centers, s_slopes]);
        Assert.Equal(expected, Save(Classifier(scale: false).Save));
        var loaded = LoadClassifier(expected);
        Assert.True(loaded.WordCounter.IncludesPairs);
        Assert.Equal(s_rule, loaded.LabelRule);

        // The intercept is 0.5 − 0.5 × 1 − 1 × 1.
        Assert.Equal([1.5, -1.5, -1.5, -1], loaded.PredictLogOdds(s_queries));
        Assert.Equal([7, -1.5, -1.5, 7], loaded.PredictLabels(s_queries));
        Assert.Equal(expected, Save(loaded.Save));

        expected = Wrap("none", ClassifierStart + PairsStep + ScalerStep + LogisticStep, [s_scales, s_centers, s_slopes]);
        Assert.Equal(expected, Save(Classifier(scale: true).Save));
        Assert.Equal([11.25, -2.75, -2.75, -1], LoadClassifier(expected).PredictLogOdds(s_queries));

        expected = Wrap("none", ClassifierStart + PairsStep + ShareStep, []);
        Assert.Equal(expected, Save(new FittedTextClassificationPipeline<PositiveShareClassificationModel>(Counter(), null,
            new(3, s_rule, 0.75, 1.0986122886681098)).Save));
        Assert.Equal(expected, Save(LoadClassifier(expected).Save));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    public void ALoadedPipelinePredictsTheSameBitsForManyScripts(int minDocuments, bool scale)
    {
        var reference = ReferenceFile.Load("word_counts.json");
        string[] documents = [.. reference.GetProperty("documents").EnumerateArray().Select(item => item.GetString()!)];
        var targets = ReferenceFile.Doubles(reference.GetProperty("targets"));
        string[] queries = [.. documents, "", "zzz unseen", "STRASSE the ΟΔΟΣ", string.Join(' ', documents)];
        var start = TextPipeline.Start(Transforms.CountWordsAndPairs(minDocuments));

        var ridge = (scale ? start.Then(Transforms.ScaleSparse()) : start).Then(Regressors.SparseRidge(0.3))
            .Fit(documents, targets, cancellationToken: Token);
        Assert.Contains(ridge.WordCounter.Words, word => word.Contains(' ', StringComparison.Ordinal));
        var bytes = Save(ridge.Save);
        var loaded = LoadRegression(bytes);
        Assert.Equal(ridge.WordCounter.Words, loaded.WordCounter.Words);
        Assert.Equal(WordCounter.CurrentUnicodeVersion, loaded.WordCounter.UnicodeVersion);
        AssertSameBits(ridge.Predict(queries), loaded.Predict(queries));
        Assert.Equal(bytes, Save(loaded.Save));

        double[] labels = [.. targets.Select(value => value > 5 ? 1.0 : 0)];
        var logistic = (scale ? start.Then(Transforms.ScaleSparse()) : start).Then(Classifiers.Logistic(0.3))
            .Fit(documents, labels, cancellationToken: Token);
        bytes = Save(logistic.Save);
        var classifier = LoadClassifier(bytes);
        Assert.Equal(logistic.WordCounter.Words, classifier.WordCounter.Words);
        AssertSameBits(logistic.PredictLogOdds(queries), classifier.PredictLogOdds(queries));
        AssertSameBits(logistic.PredictProbabilities(queries), classifier.PredictProbabilities(queries));
        Assert.Equal(bytes, Save(classifier.Save));
    }

    [Fact]
    public void TheVersionFollowsThePlanAndNotTheWordsThatItKeeps()
    {
        // No pair is in two of these documents, so both plans keep the same two words.
        string[] documents = ["a b", "b a"];
        foreach (var (counter, version) in new[] { (Transforms.CountWords(2), 1), (Transforms.CountWordsAndPairs(2), 2) })
        {
            var start = TextPipeline.Start(counter);
            var ridge = start.Then(Regressors.SparseRidge(1)).Fit(documents, [1, 2], cancellationToken: Token);
            Assert.Equal(["a", "b"], ridge.WordCounter.Words);
            var bytes = Save(ridge.Save);
            Assert.Equal(version, VersionOf(bytes));
            Assert.Equal(version == 2, LoadRegression(bytes).WordCounter.IncludesPairs);

            var logistic = start.Then(Classifiers.Logistic(1)).Fit(documents, [0, 1], cancellationToken: Token);
            bytes = Save(logistic.Save);
            Assert.Equal(version, VersionOf(bytes));
            Assert.Equal(version == 2, LoadClassifier(bytes).WordCounter.IncludesPairs);
        }

        static int VersionOf(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes);
            return SavedFileInfo.Read(stream).Version;
        }
    }

    [Fact]
    public void AChosenThresholdStaysWithThePairs()
    {
        // The two kinds of document have the same words in another order, so only the pairs tell them apart.
        string[] documents = ["cheap not quiet", "quiet not cheap", "cheap not quiet", "quiet not cheap"];
        double[] labels = [1, 0, 1, 0];
        var plan = TextPipeline.Start(Transforms.CountWordsAndPairs(1)).Then(Classifiers.Logistic(0.3, new LabelRule(threshold: 1)));
        var selected = Validation.SelectThreshold(plan, documents, labels, Splits.FromAssignments([0, 0, 1, 1]),
            new ThresholdSearch(ValidationScore.TotalCost(new LabelRule(), 1, 1)), cancellationToken: Token);
        var loaded = LoadClassifier(Save(selected.Save));
        Assert.Equal(selected.LabelRule, loaded.LabelRule);
        Assert.NotEqual(1, loaded.LabelRule.Threshold);
        Assert.Equal(labels, loaded.PredictLabels(documents));
        AssertSameBits(selected.ProbabilityModel.PredictProbabilities(documents), loaded.PredictProbabilities(documents));
    }

    // The place of the item in the list that the error must name.
    [Theory]
    // The first word is not in the list, then the second one, then both.
    [InlineData(0, """["a b","b","c"]""")]
    [InlineData(1, """["a","a b","c"]""")]
    [InlineData(1, """["a","b c","d"]""")]
    // Not exactly two words with one space between them.
    [InlineData(1, """["a","a a a","b"]""")]
    [InlineData(1, """["a","a  b","b"]""")]
    [InlineData(1, """["a","a ","b"]""")]
    [InlineData(0, """[" a","a","b"]""")]
    [InlineData(0, """["  ","a","b"]""")]
    [InlineData(1, """["a","a\tb","b"]""")]
    [InlineData(1, """["a","a\u00a0b","b"]""")]
    // A word in another form, inside a pair and alone.
    [InlineData(1, """["a","a B","b"]""")]
    [InlineData(1, """["a","B","b"]""")]
    // Out of order, and twice.
    [InlineData(2, """["a","b","a b"]""")]
    [InlineData(2, """["a","a a","a a"]""")]
    public void AnInvalidPairFailsAtItsPlace(int position, string words)
    {
        var step = $$"""{"kind":"wordAndPairCounter","unicodeVersion":"18.0.0","words":{{words}}},""";
        foreach (var load in Loads(step))
        {
            var error = Assert.Throws<FormatException>(load);
            Assert.StartsWith("InvalidValue. ", error.Message, StringComparison.Ordinal);
            Assert.Contains($"words[{position}]", error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("DimensionMismatch", """["a","a b","b","b a"]""")]
    [InlineData("DimensionMismatch", """["a","b"]""")]
    [InlineData("InvalidValue", "[0,1,2]")]
    [InlineData("InvalidText", """["a","a b\ud801","b"]""")]
    public void AnInvalidListFailsWithItsWord(string word, string words)
    {
        var step = $$"""{"kind":"wordAndPairCounter","unicodeVersion":"18.0.0","words":{{words}}},""";
        Assert.All(Loads(step), load => AssertWord(word, load));
    }

    [Fact]
    public void EachVersionHasOneFirstStep()
    {
        var single = PairsStep.Replace("wordAndPairCounter", "wordCounter", StringComparison.Ordinal);
        Assert.All(Loads(single), load => AssertWord("UnsupportedContent", load));
        Assert.All(Loads(PairsStep, version: 1), load => AssertWord("UnsupportedContent", load));
        Assert.All(Loads(single, version: 1), load => AssertWord("InvalidValue", load));
        Assert.All(Loads(PairsStep, version: 3), load => AssertWord("UnknownVersion", load));
        Assert.All(Loads(PairsStep.Replace("\"words\"", "\"minDocuments\":2,\"words\"", StringComparison.Ordinal)),
            load => AssertWord("UnknownField", load));

        // The formats for numerical features have no counter at all.
        var content = RegressionStart.Replace("text-pipeline\",\"version\":2", "sparse-pipeline\",\"version\":1", StringComparison.Ordinal);
        AssertWord("UnknownStep", () => SparsePipeline.Load<ISparseRegressionModel>(
            new MemoryStream(Wrap("none", content + PairsStep + ScalerStep + RidgeStep, [s_scales, s_slopes]))));
        content = ClassifierStart.Replace("text-classifier\",\"version\":2", "binary-classifier\",\"version\":1", StringComparison.Ordinal);
        AssertWord("UnknownStep", () => SparsePipeline.LoadClassifier<ISparseBinaryClassificationModel>(
            new MemoryStream(Wrap("none", content + PairsStep + ScalerStep + LogisticStep, [s_scales, s_centers, s_slopes]))));
    }

    [Fact]
    public void AFileKeepsTheUnicodeVersionOfItsPairs()
    {
        var older = PairsStep.Replace("18.0.0", "9.0.0", StringComparison.Ordinal);
        var bytes = Wrap("none", RegressionStart + older + RidgeStep, [s_slopes]);
        var loaded = LoadRegression(bytes);
        Assert.Equal(new Version(9, 0, 0), loaded.WordCounter.UnicodeVersion);
        Assert.Equal(bytes, Save(loaded.Save));

        // The word fails before its pair, so the error names both versions.
        foreach (var load in Loads(older.Replace("the\"", "THE\"", StringComparison.Ordinal)))
        {
            var error = Assert.Throws<FormatException>(load);
            Assert.Contains($"Unicode {WordCounter.CurrentUnicodeVersion}, not 9.0.0", error.Message, StringComparison.Ordinal);
            Assert.Contains("words[2]", error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnErrorDoesNotRepeatAPair()
    {
        var (manifest, arrays) = Parts(Save(Regression(scale: false).Save));
        manifest["content"]!["steps"]![0]!["words"] = new JsonArray("jo", "jo smith", "x");
        var error = Assert.Throws<FormatException>(() => LoadRegression(Raw(manifest.ToJsonString(), [.. arrays.Values])));
        Assert.DoesNotContain("smith", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("jo", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    public void ChangedBytesGiveNoOtherException(ulong seed)
    {
        // Change random bytes of the words or of the arrays, then add a correct checksum.
        var random = new Philox(seed);
        byte[][] files = [Save(Regression(scale: true).Save), Save(Classifier(scale: false).Save)];
        var loads = 0;
        for (var round = 0; round < 3000; round++)
        {
            var bytes = files[round % 2].ToArray();
            var arrays = bytes.Length - 32 - (2 * 3 * sizeof(double));
            var words = bytes.AsSpan().IndexOf("\"words\":["u8) + "\"words\":["u8.Length;
            Assert.True(words < arrays && BinaryPrimitives.ReadInt64LittleEndian(bytes) < words);
            if (round % 4 < 2)
            {
                Change(bytes, arrays, 1 + (round % 3), random);
            }
            else
            {
                // Most other bytes are not JSON, so use the letters and signs of the list itself.
                var list = "\"café\",\"café the\",\"the\""u8;
                Assert.True(bytes.AsSpan(words).StartsWith(list));
                bytes[words + (int)(random.NextDouble() * list.Length)] = list[(int)(random.NextDouble() * list.Length)];
                Change(bytes, 0, 0, random);
            }

            Exception? error;
            try
            {
                error = round % 2 == 0
                    ? Predict(LoadRegression(bytes).Predict)
                    : Predict(LoadClassifier(bytes).PredictLabels);
            }
            catch (FormatException)
            {
                continue;
            }

            loads++;
            Assert.True(error is null or OverflowException, error?.ToString());
        }

        // Some changes put back the same letter, and most changes to a number are still valid.
        Assert.InRange(loads, 500, 2500);

        static Exception? Predict(Func<IReadOnlyList<string>, double[]> predict) => Record.Exception(() => predict(s_queries));
    }

    [Fact]
    public void PairsCountTowardTheManifestLimit()
    {
        var limits = new SavedFileLimits { MaxManifestBytes = 64 };
        foreach (var save in new Action<Stream, SavedFileLimits?>[] { Regression(scale: false).Save, Classifier(scale: false).Save })
        {
            using var stream = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => save(stream, limits));
            Assert.StartsWith("LimitExceeded. ", error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }
    }

    // Both loads of a file whose first step is the given one.
    private static Action[] Loads(string step, int version = 2)
    {
        var regression = Wrap("none", Start(RegressionStart) + step + RidgeStep, [s_slopes]);
        var classifier = Wrap("none", Start(ClassifierStart) + step + LogisticStep, [s_centers, s_slopes]);
        return [() => LoadRegression(regression), () => LoadClassifier(classifier)];

        string Start(string start) => start.Replace("\"version\":2", $"\"version\":{version}", StringComparison.Ordinal);
    }

    private static FittedWordCounter Counter() => new(["café", "café the", "the"], new(18, 0, 0), includesPairs: true);

    private static FittedTextPipeline<SparseRidgeRegressionModel> Regression(bool scale) =>
        new(Counter(), scale ? new([2, 0.25, 0.5]) : null, new(2.5, 0, [0.5, 4, -1], 0, 3, 4, 1e-9));

    private static FittedTextClassificationPipeline<LogisticClassificationModel> Classifier(bool scale) =>
        new(Counter(), scale ? new([2, 0.25, 0.5]) : null, new(0.5, [1, 0, -1], [0.5, 4, -1], s_rule, 3, 4, 1e-9));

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
