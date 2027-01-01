// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Text;
using System.Text.Json.Nodes;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning;

/// <summary>Covers files that hold words and a classifier. <see cref="SavedTextPipelineTests"/> covers more invalid words,
/// and <see cref="SavedClassifierTests"/> more invalid classifiers. The readers share the code for each step.</summary>
public sealed class SavedTextClassifierTests
{
    // Version 1 of the format, written out by hand. Every later version of the library must still read it.
    private const string Start =
        """{"format":"axiotypic.text-classifier","version":1,"features":2,"elementType":"float64","labelRule":""" +
        """{"positiveLabel":7,"negativeLabel":-1.5,"threshold":0.25,"tieIsPositive":false},"steps":[""";

    private const string WordsStep = """{"kind":"wordCounter","unicodeVersion":"18.0.0","words":["café","the"]},""";

    private const string ScalerStep = """{"kind":"sparseScaler","scales":{"array":"scales"}},""";

    private const string LogisticStep =
        """{"kind":"logistic","penalty":3,"centerLogOdds":0.5,"centers":{"array":"centers"},"slopes":{"array":"slopes"}""" +
        ""","iterations":4,"errorBound":1E-09}]}""";

    private const string ShareStep = """{"kind":"positiveShare","positiveShare":0.75,"logOdds":1.0986122886681098}]}""";

    private static readonly LabelRule s_rule = new(positiveLabel: 7, negativeLabel: -1.5, threshold: 0.25, tieIsPositive: false);
    private static readonly string[] s_queries = ["The CAFE\u0301, the bird", "", "café Café CAFÉ cafe\u0301"];

    // The example in the package's README. Two documents must contain a word, so "green" is not in the list.
    private static readonly string[] s_notes = ["red red", "blue", "red", "blue"];
    private static readonly double[] s_noteLabels = [1, 0, 1, 0];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheStartOfAFileSaysWhatItHolds()
    {
        var bytes = Save(Small(scale: true));
        using var stream = new MemoryStream(bytes);
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.text-classifier", 1, SavedTrainingData.None, bytes.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
    }

    [Fact]
    public void AFileHasTheDocumentedText()
    {
        SavedArray[] model = [Vector<double>("centers", 1, -1), Vector("slopes", -3, 0.5)];
        var expected = Wrap("none", Start + WordsStep + LogisticStep, model);
        Assert.Equal(expected, Save(Small(scale: false)));
        var loaded = Load<LogisticClassificationModel>(expected);
        Assert.Null(loaded.Scaler);
        Assert.Equal(["café", "the"], loaded.WordCounter.Words);
        Assert.Equal((s_rule, SavedTrainingData.None), (loaded.LabelRule, loaded.TrainingData));
        Assert.Equal((4, 3, 4, 1e-9),
            (loaded.Model.Intercept, loaded.Model.Penalty, loaded.Model.Iterations, loaded.Model.ErrorBound));

        // The intercept is 0.5 + 3 × 1 + 0.5 × 1. The rows of counts are (1, 2), (0, 0) and (4, 0).
        Assert.Equal([2, 4, -8], loaded.PredictLogOdds(s_queries));
        Assert.Equal([7, 7, -1.5], loaded.PredictLabels(s_queries));
        Assert.Equal(expected, Save(loaded));

        expected = Wrap("none", Start + WordsStep + ScalerStep + LogisticStep, [Vector("scales", 2, 0.5), .. model]);
        Assert.Equal(expected, Save(Small(scale: true)));
        loaded = Load<LogisticClassificationModel>(expected);
        Assert.Equal([2, 0.5], loaded.Scaler!.Scales);

        // Dividing by the scales gives (0.5, 4), (0, 0) and (2, 0).
        Assert.Equal([4.5, 4, -2], loaded.PredictLogOdds(s_queries));
        Assert.Equal([1 / (1 + Math.Exp(-4.5)), 1 / (1 + Math.Exp(-4)), 1 / (1 + Math.Exp(2))],
            loaded.PredictProbabilities(s_queries), (left, right) => Math.Abs(left - right) <= 1e-15);
        Assert.Equal([7, 7, -1.5], loaded.PredictLabels(s_queries));
        Assert.Equal(expected, Save(loaded));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABaselineHasTheDocumentedText(bool scale)
    {
        // The share of positive rows needs no scaler before it, unlike in the format for numerical features.
        var pipeline = new FittedTextClassificationPipeline<PositiveShareClassificationModel>(Words("café", "the"),
            scale ? new([2, 0.5]) : null, new(2, s_rule, 0.75, 1.0986122886681098));
        var expected = Wrap("none", Start + WordsStep + (scale ? ScalerStep : "") + ShareStep,
            scale ? [Vector("scales", 2, 0.5)] : []);
        Assert.Equal(expected, Save(pipeline));
        var loaded = Load<PositiveShareClassificationModel>(expected);
        Assert.Equal(0.75, loaded.Model.PositiveShare);
        AssertSamePredictions(pipeline, loaded, s_queries);
        Assert.Equal([7, 7, 7], loaded.PredictLabels(s_queries));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnUnknownWordKeepsItsProbabilityAndItsDecisionAtATie(bool scale)
    {
        string[] queries = ["green", "", "Red, RED red!", "blue red", "BLUE"];
        var pipeline = Notes(new LabelRule());
        var loaded = Load<LogisticClassificationModel>(Save(pipeline));
        AssertSamePredictions(pipeline, loaded, queries);
        var probability = loaded.PredictProbabilities(queries)[0];
        Assert.Equal(probability, loaded.PredictProbabilities(queries)[1]);
        if (!scale)
        {
            // The value that issue 1481 gives.
            Assert.Equal(0.428100, probability, 0.000001);
        }

        // The rule does not change the fit, so "green" now lies exactly on the threshold.
        foreach (var tieIsPositive in new[] { true, false })
        {
            var tied = Notes(new LabelRule(threshold: probability, tieIsPositive: tieIsPositive));
            loaded = Load<LogisticClassificationModel>(Save(tied));
            Assert.Equal(probability, loaded.PredictProbabilities(queries)[0]);
            Assert.Equal(new LabelRule(1, 0, probability, tieIsPositive), loaded.LabelRule);

            // A probability can differ in its last digit in a batch of another size, so score the same batch.
            Assert.Equal(tieIsPositive ? [1, 1] : [0d, 0], loaded.PredictLabels(queries)[..2]);
            AssertSamePredictions(tied, loaded, queries);
        }

        FittedTextClassificationPipeline<LogisticClassificationModel> Notes(LabelRule rule) =>
            Plan(2, scale, Classifiers.Logistic(1, rule)).Fit(s_notes, s_noteLabels, cancellationToken: Token);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALoadedClassifierPredictsTheSameBitsForManyScripts(bool scale)
    {
        var reference = ReferenceFile.Load("word_counts.json");
        string[] documents = [.. reference.GetProperty("documents").EnumerateArray().Select(item => item.GetString()!)];
        double[] labels = [.. ReferenceFile.Doubles(reference.GetProperty("targets")).Select(value => value > 5 ? -0.0 : 3.5)];
        var rule = new LabelRule(-0.0, 3.5, 1.0 / 3, tieIsPositive: false);
        var pipeline = Plan(1, scale, Classifiers.Logistic(0.3, rule)).Fit(documents, labels, cancellationToken: Token);
        var bytes = Save(pipeline);
        var loaded = Load<ISparseBinaryClassificationModel>(bytes);
        Assert.IsType<LogisticClassificationModel>(loaded.Model);
        Assert.Equal(pipeline.WordCounter.Words, loaded.WordCounter.Words);
        Assert.Equal(WordCounter.CurrentUnicodeVersion, loaded.WordCounter.UnicodeVersion);
        Assert.Equal(pipeline.Scaler?.Scales.ToArray(), loaded.Scaler?.Scales.ToArray());
        AssertSamePredictions(pipeline, loaded, [.. documents, "", "zzz unseen", "STRASSE the ΟΔΟΣ"]);
        Assert.Equal(bytes, Save(loaded));
    }

    [Fact]
    public void AFileHoldsTheWordsAndNoDocument()
    {
        var plan = Plan(2, false, Classifiers.Logistic(1));
        var pipeline = plan.Fit([.. s_notes, "Red zebra", "blue walrus"], [.. s_noteLabels, 1, 0], cancellationToken: Token);
        var text = Encoding.UTF8.GetString(Save(pipeline));
        Assert.Contains("\"words\":[\"blue\",\"red\"]", text, StringComparison.Ordinal);
        Assert.DoesNotContain("zebra", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("walrus", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("red red", text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(SavedTrainingData.None, pipeline.TrainingData);
        AssertForeseesTrainingData(SavedTrainingData.None, pipeline.TryGetSavedTrainingData, pipeline.Save);
    }

    // A word's place in the list is its column, so these are the ways in which a column can be wrong.
    [Theory]
    [InlineData("DimensionMismatch", """[]""")]
    [InlineData("DimensionMismatch", """["a"]""")]
    [InlineData("DimensionMismatch", """["a","b","c"]""")]
    [InlineData("InvalidValue", """["b","a"]""")]
    [InlineData("InvalidValue", """["a","a"]""")]
    [InlineData("InvalidValue", """{"a":0,"b":1}""")]
    [InlineData("InvalidValue", "[0,1]")]
    [InlineData("InvalidValue", """["a","B"]""")]
    [InlineData("InvalidValue", """["a","b c"]""")]
    public void AnInvalidListOfWordsFailsWithItsWord(string word, string words)
    {
        var step = $$"""{"kind":"wordCounter","unicodeVersion":"18.0.0","words":{{words}}},""";
        var bytes = Wrap("none", Start + step + LogisticStep, [Vector<double>("centers", 1, -1), Vector("slopes", -3, 0.5)]);
        AssertWord(word, () => Load<ISparseBinaryClassificationModel>(bytes));
    }

    [Fact]
    public void AnotherUnicodeVersionLoadsOnlyIfItsWordsAreStillWords()
    {
        var (manifest, arrays) = Parts(Save(Small(scale: false)));
        var step = manifest["content"]!["steps"]![0]!;
        step["unicodeVersion"] = "9.0.0";
        var bytes = Raw(manifest.ToJsonString(), [.. arrays.Values]);
        var loaded = Load<LogisticClassificationModel>(bytes);
        Assert.Equal(new Version(9, 0, 0), loaded.WordCounter.UnicodeVersion);
        Assert.Equal([2, 4, -8], loaded.PredictLogOdds(s_queries));

        // A second save keeps the version that gave the words.
        Assert.Equal(new Version(9, 0, 0), Load<LogisticClassificationModel>(Save(loaded)).WordCounter.UnicodeVersion);

        step["words"] = new JsonArray("Smith", "the");
        bytes = Raw(manifest.ToJsonString(), [.. arrays.Values]);
        var error = Assert.Throws<FormatException>(() => Load<LogisticClassificationModel>(bytes));
        Assert.StartsWith("InvalidValue. ", error.Message, StringComparison.Ordinal);
        Assert.Contains($"Unicode {WordCounter.CurrentUnicodeVersion}, not 9.0.0", error.Message, StringComparison.Ordinal);
        Assert.Contains("words[0]", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Smith", error.Message, StringComparison.OrdinalIgnoreCase);

        step["unicodeVersion"] = "18.0";
        bytes = Raw(manifest.ToJsonString(), [.. arrays.Values]);
        AssertWord("InvalidValue", () => Load<LogisticClassificationModel>(bytes));
    }

    // The word, the place in the file, the field and its new value. No value removes the field.
    [Theory]
    [InlineData("UnknownVersion", "", "version", "4")]
    [InlineData("UnknownField", "", "extra", "1")]
    [InlineData("MissingField", "", "labelRule", "")]
    [InlineData("InvalidValue", "", "features", "0")]
    [InlineData("DimensionMismatch", "", "features", "1")]
    [InlineData("DimensionMismatch", "", "features", "2147483647")]
    [InlineData("InvalidValue", "labelRule", "negativeLabel", "7")]
    [InlineData("InvalidValue", "labelRule", "threshold", "1.1")]
    [InlineData("MissingField", "labelRule", "tieIsPositive", "")]
    [InlineData("UnknownField", "steps/0", "minDocuments", "2")]
    [InlineData("MissingField", "steps/0", "words", "")]
    [InlineData("MissingField", "steps/0", "unicodeVersion", "")]
    [InlineData("UnknownStep", "steps/1", "kind", "\"standardizer\"")]
    [InlineData("UnknownStep", "steps/2", "kind", "\"sparseRidge\"")]
    [InlineData("InvalidReference", "steps/1", "scales", "{\"array\":\"other\"}")]
    [InlineData("InvalidValue", "steps/2", "penalty", "0")]
    public void AChangedManifestFailsWithItsWord(string word, string path, string field, string json)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(json);
        var (manifest, arrays) = Parts(Save(Small(scale: true)));
        JsonNode node = manifest["content"]!;
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            node = int.TryParse(part, out var index) ? node[index]! : node[part]!;
        }

        if (json.Length == 0)
        {
            Assert.True(node.AsObject().Remove(field));
        }
        else
        {
            node[field] = JsonNode.Parse(json);
        }

        AssertWord(word, () => Load<ISparseBinaryClassificationModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""[{"kind":"wordCounter"}]""")]
    [InlineData("""[{"kind":"logistic"}]""")]
    [InlineData("""[{"kind":"sparseScaler"},{"kind":"logistic"}]""")]
    [InlineData("""[{"kind":"wordCounter"},{"kind":"sparseScaler"}]""")]
    [InlineData("""[{"kind":"wordCounter"},{"kind":"wordCounter"},{"kind":"logistic"}]""")]
    [InlineData("""[{"kind":"sparseScaler"},{"kind":"wordCounter"},{"kind":"logistic"}]""")]
    [InlineData("""[{"kind":"wordCounter"},{"kind":"sparseScaler"},{"kind":"logistic"},{"kind":"logistic"}]""")]
    public void OtherOrdersOfTheStepsFail(string steps) => AssertWord("UnsupportedContent",
        () => Load<ISparseBinaryClassificationModel>(Wrap("none", Start[..^1] + steps + "}", [])));

    [Fact]
    public void AnArrayThatDoesNotFitTheWordsFailsWithItsWord()
    {
        Check<double>("DimensionMismatch", "scales", 1);
        Check<double>("DimensionMismatch", "centers", 1, 1, 1);
        Check<double>("DimensionMismatch", "slopes", 1);
        Check<int>("UnknownType", "slopes", 1, 2);
        Check<double>("InvalidValue", "scales", 0, 1);
        Check("InvalidValue", "slopes", 1, double.NaN);

        static void Check<T>(string word, string name, params T[] values) where T : unmanaged
        {
            var (manifest, arrays) = Parts(Save(Small(scale: true)));
            arrays[name] = Vector(name, values);
            var bytes = Raw(manifest.ToJsonString(), [.. arrays.Values]);
            AssertWord(word, () => Load<ISparseBinaryClassificationModel>(bytes));
        }
    }

    [Fact]
    public void EachLoadAcceptsOnlyItsOwnFormatAndModel()
    {
        var bytes = Save(Small(scale: true));
        AssertWord("UnsupportedContent", () => Load<PositiveShareClassificationModel>(bytes));
        AssertWord("UnknownFormat", () => TextPipeline.Load<ISparseRegressionModel>(new MemoryStream(bytes)));
        AssertWord("UnknownFormat", () => SparsePipeline.LoadClassifier<ISparseBinaryClassificationModel>(new MemoryStream(bytes)));
        AssertWord("UnknownFormat", () => Pipeline.LoadClassifier<IBinaryClassificationModel>(new MemoryStream(bytes)));
        AssertWord("UnknownFormat", () => LogisticClassificationModel.Load(new MemoryStream(bytes)));

        var ridge = TextPipeline.Start(Transforms.CountWords()).Then(Regressors.SparseRidge(1))
            .Fit(s_notes, s_noteLabels, cancellationToken: Token);
        AssertWord("UnknownFormat", () => Load<ISparseBinaryClassificationModel>(SaveWith(ridge.Save)));
        AssertWord("UnknownFormat", () => Load<ISparseBinaryClassificationModel>(SaveWith(Small(scale: true).Model.Save)));

        // The word counter is not a step of the format for numerical features, whatever a file calls itself.
        var (manifest, arrays) = Parts(bytes);
        manifest["content"]!["format"] = "axiotypic.binary-classifier";
        var renamed = Raw(manifest.ToJsonString(), [.. arrays.Values]);
        AssertWord("UnknownStep", () => SparsePipeline.LoadClassifier<ISparseBinaryClassificationModel>(new MemoryStream(renamed)));

        (manifest, arrays) = Parts(bytes);
        manifest["trainingData"] = "derived";
        AssertWord("InvalidValue", () => Load<ISparseBinaryClassificationModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));
    }

    [Fact]
    public void WhatCannotBeSavedWritesNothing()
    {
        var model = Small(scale: false).Model;
        AssertNotSaved("DimensionMismatch. ", new(Words("a", "b", "c"), null, model));
        AssertNotSaved("DimensionMismatch. ", new(Words("a", "b", "c"), new([1, 1]), model));
        AssertNotSaved("DimensionMismatch. ", new(Words("a", "b"), new([1, 1, 1]), model));

        var nested = TextPipeline.Start(Transforms.CountWords())
            .Then(SparsePipeline.Start(Transforms.ScaleSparse()).Then(Classifiers.Logistic(1)))
            .Fit(s_notes, s_noteLabels, cancellationToken: Token);
        AssertNoBytes("UnknownStep. ", nested.Save);
        Assert.Throws<ArgumentNullException>("destination", () => nested.Save(null!));
        Assert.Throws<NotSupportedException>(() => nested.TrainingData);
        AssertHasNoSavedForm(nested.TryGetSavedTrainingData);

        static void AssertNotSaved(string start, FittedTextClassificationPipeline<LogisticClassificationModel> pipeline) =>
            AssertNoBytes(start, pipeline.Save);
    }

    [Fact]
    public void SaveAndLoadApplyTheLimitsAndLeaveTheStreamOpen()
    {
        var pipeline = Small(scale: true);
        var bytes = Save(pipeline);
        foreach (var limits in new SavedFileLimits[]
        {
            new() { MaxFileBytes = bytes.Length - 1 },
            new() { MaxManifestBytes = 64 },
            new() { MaxHeaderBytes = 64 },
            new() { MaxArrays = 4 },
        })
        {
            AssertNoBytes("LimitExceeded. ", (stream, _) => pipeline.Save(stream, limits));
            AssertWord("LimitExceeded", () =>
                TextPipeline.LoadClassifier<ISparseBinaryClassificationModel>(new MemoryStream(bytes), limits));
        }

        using var stream = new MemoryStream();
        pipeline.Save(stream);
        stream.Position = 0;
        AssertSamePredictions(pipeline, TextPipeline.LoadClassifier<LogisticClassificationModel>(stream), s_queries);
        Assert.Equal(bytes.Length, stream.Position);
        Assert.Throws<ArgumentNullException>("destination", () => pipeline.Save(null!));
        Assert.Throws<ArgumentNullException>("source", () =>
            TextPipeline.LoadClassifier<ISparseBinaryClassificationModel>(null!));
    }

    [Fact]
    public void ALongListOfWordsCountsTowardTheManifestLimit()
    {
        // 130,000 words of eight letters, more than the limit on columns, which does not apply here.
        string[] words = [.. Enumerable.Range(0, 130_000).Select(i => "w" + i.ToString("D7", null))];
        Assert.True(words.Length > SavedFileLimits.Default.MaxColumns);
        var slopes = new double[words.Length];
        slopes[^1] = 2;
        var pipeline = new FittedTextClassificationPipeline<LogisticClassificationModel>(new(words, new(18, 0, 0)), null,
            new(0.5, new double[words.Length], slopes, s_rule, 3, 4, 1e-9));
        var bytes = Save(pipeline);
        var loaded = Load<LogisticClassificationModel>(bytes);
        Assert.Equal(words, loaded.WordCounter.Words);
        Assert.Equal([4.5, 0.5], loaded.PredictLogOdds(["W0129999 w0129999", "w0130000"]));

        var limits = new SavedFileLimits { MaxManifestBytes = 1 << 20 };
        AssertNoBytes("LimitExceeded. ", (stream, _) => pipeline.Save(stream, limits));
        AssertWord("LimitExceeded", () =>
            TextPipeline.LoadClassifier<LogisticClassificationModel>(new MemoryStream(bytes), limits));
    }

    [Fact]
    public void ACutOrChangedFileFails()
    {
        var bytes = Save(Small(scale: true));
        for (var length = 0; length < bytes.Length; length++)
        {
            AssertWord("Truncated", () => Load<ISparseBinaryClassificationModel>(bytes[..length]));
        }

        AssertWord("TrailingData", () => Load<ISparseBinaryClassificationModel>([.. bytes, 0]));
        for (var i = 0; i < bytes.Length; i++)
        {
            var changed = bytes.ToArray();
            changed[i] ^= 1;
            Assert.Throws<FormatException>(() => Load<ISparseBinaryClassificationModel>(changed));
        }
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    public void ChangedNumbersGiveNoOtherException(ulong seed)
    {
        // Change random bytes of the manifest or of the arrays, then add a correct checksum.
        var random = new Philox(seed);
        byte[][] files = [Save(Small(scale: false)), Save(Small(scale: true))];
        var loads = 0;
        for (var round = 0; round < 3000; round++)
        {
            var bytes = files[round % 2].ToArray();
            var arrays = bytes.Length - 32 - (2 * (2 + (round % 2)) * sizeof(double));
            var start = random.NextDouble() < 0.5 ? arrays : 8 + (int)BinaryPrimitives.ReadInt64LittleEndian(bytes);
            Change(bytes, start, 1 + (round % 3), random);
            FittedTextClassificationPipeline<ISparseBinaryClassificationModel> loaded;
            try
            {
                loaded = Load<ISparseBinaryClassificationModel>(bytes);
            }
            catch (FormatException)
            {
                continue;
            }

            loads++;
            var error = Record.Exception(() => loaded.PredictLabels(s_queries));
            Assert.True(error is null or OverflowException, error?.ToString());
        }

        // Most changes to the manifest make it invalid, and most changes to a number do not.
        Assert.InRange(loads, 500, 2500);
    }

    private static TextClassificationPipeline<LogisticClassificationModel> Plan(int minDocuments, bool scale,
        LogisticClassifier classifier)
    {
        var start = TextPipeline.Start(Transforms.CountWords(minDocuments));
        return (scale ? start.Then(Transforms.ScaleSparse()) : start).Then(classifier);
    }

    private static FittedTextClassificationPipeline<LogisticClassificationModel> Small(bool scale) => new(
        Words("café", "the"), scale ? new([2, 0.5]) : null, new(0.5, [1, -1], [-3, 0.5], s_rule, 3, 4, 1e-9));

    private static FittedWordCounter Words(params string[] words) => new(words, new(18, 0, 0));

    private static void AssertSamePredictions<TExpected, TActual>(FittedTextClassificationPipeline<TExpected> expected,
        FittedTextClassificationPipeline<TActual> actual, string[] documents)
        where TExpected : ISparseBinaryClassificationModel where TActual : ISparseBinaryClassificationModel
    {
        AssertSameBits(expected.PredictLogOdds(documents), actual.PredictLogOdds(documents));
        AssertSameBits(expected.PredictProbabilities(documents), actual.PredictProbabilities(documents));
        AssertSameBits(expected.PredictLabels(documents), actual.PredictLabels(documents));
    }

    private static void AssertNoBytes(string start, Action<Stream, SavedFileLimits?> save)
    {
        using var stream = new MemoryStream();
        var error = Assert.Throws<NotSupportedException>(() => save(stream, null));
        Assert.StartsWith(start, error.Message, StringComparison.Ordinal);
        Assert.Equal(0, stream.Length);
    }

    private static byte[] Save<TModel>(FittedTextClassificationPipeline<TModel> pipeline)
        where TModel : ISparseBinaryClassificationModel => SaveWith(pipeline.Save);

    private static byte[] SaveWith(Action<Stream, SavedFileLimits?> save)
    {
        using var stream = new MemoryStream();
        save(stream, null);
        return stream.ToArray();
    }

    private static FittedTextClassificationPipeline<TModel> Load<TModel>(byte[] bytes)
        where TModel : ISparseBinaryClassificationModel
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return TextPipeline.LoadClassifier<TModel>(stream);
    }
}
