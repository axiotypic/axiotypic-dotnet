// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text;
using System.Text.Json.Nodes;
using Axiotypic.Numerics;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning;

/// <summary>Covers files that hold words and a classifier for several classes. <see cref="SavedTextPipelineTests"/> covers
/// more invalid words, and <see cref="SavedMulticlassClassifierTests"/> more invalid classifiers. The readers share the code
/// for each step.</summary>
public sealed class SavedTextMulticlassTests
{
    // Version 1 of the format, written out by hand. Every later version of the library must still read it.
    private const string Start =
        """{"format":"axiotypic.text-multiclass-classifier","version":1,"features":2,"elementType":"float64","classes":""" +
        """["low","Mid é","high"],"tieRule":"firstDeclared","steps":[""";

    private const string WordsStep = """{"kind":"wordCounter","unicodeVersion":"18.0.0","words":["café","the"]},""";

    private const string ScalerStep = """{"kind":"sparseScaler","scales":{"array":"scales"}},""";

    private const string WeighterStep = """{"kind":"wordWeighter","weights":{"array":"weights"}},""";

    private const string LogisticStep =
        """{"kind":"multinomialLogistic","penalty":3,"centerScores":{"array":"centerScores"},"centers":{"array":"centers"}""" +
        ""","slopes":{"array":"slopes"},"iterations":4,"errorBound":1E-09}]}""";

    private static readonly ClassLabels s_classes = new("low", "Mid é", "high");
    private static readonly string[] s_queries = ["The CAFE\u0301, the bird", "", "café Café CAFÉ cafe\u0301"];

    private static readonly SavedArray[] s_model =
    [
        Vector("centerScores", 0.5, 0, -1), Vector<double>("centers", 1, -1),
        SavedArray.Create<double>("slopes", new[] { 1, 0, 0, 2, -1, 0.5 }, 3, 2),
    ];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AFileHasTheDocumentedText()
    {
        // The rows of counts are (1, 2), (0, 0) and (4, 0).
        Check(null, null, WordsStep, [], [0.5, 6, 0.5, -0.5, 2, 0.5, 3.5, 2, -3.5], ["Mid é", "Mid é", "low"]);

        // Dividing by the scales gives (0.5, 4), (0, 0) and (2, 0).
        Check(null, new([2, 0.5]), WordsStep + ScalerStep, [Vector("scales", 2, 0.5)],
            [0, 10, 2, -0.5, 2, 0.5, 1.5, 2, -1.5], ["Mid é", "Mid é", "Mid é"]);

        static void Check(FittedWordWeighter? weighter, FittedSparseScaler? scaler, string steps, SavedArray[] arrays,
            double[] scores, string[] labels)
        {
            var expected = Wrap("none", Start + steps + LogisticStep, [.. arrays, .. s_model]);
            Assert.Equal(expected, Save(Small(weighter, scaler)));
            var loaded = Load<MultinomialLogisticClassificationModel>(expected);
            Assert.Equal(["café", "the"], loaded.WordCounter.Words);
            Assert.Equal((weighter is null, scaler is null), (loaded.Weighter is null, loaded.Scaler is null));
            Assert.Equal(["low", "Mid é", "high"], loaded.Classes.Labels);
            Assert.Equal((SavedTrainingData.None, 3, 4, 1e-9),
                (loaded.TrainingData, loaded.Model.Penalty, loaded.Model.Iterations, loaded.Model.ErrorBound));
            var probabilities = loaded.PredictProbabilities(s_queries);
            for (var row = 0; row < 3; row++)
            {
                var sum = scores.Skip(row * 3).Take(3).Sum(Math.Exp);
                for (var k = 0; k < 3; k++)
                {
                    Assert.Equal(Math.Exp(scores[(row * 3) + k]) / sum, probabilities[row, k], 1e-15);
                }
            }

            Assert.Equal(labels, loaded.PredictLabels(s_queries));
            Assert.Equal(expected, Save(loaded));
        }
    }

    [Fact]
    public void WordWeightsAndPairsAreInTheFirstVersion()
    {
        var expected = Wrap("none", Start + WordsStep + WeighterStep + LogisticStep, [Vector("weights", 1.5, 1), .. s_model]);
        Assert.Equal(expected, Save(Small(new([1.5, 1]), null)));
        var loaded = Load<MultinomialLogisticClassificationModel>(expected);
        Assert.Equal([1.5, 1], loaded.Weighter!.Weights);
        AssertSamePredictions(Small(new([1.5, 1]), null), loaded, s_queries);

        var pairs = new FittedTextMulticlassClassificationPipeline<MultinomialLogisticClassificationModel>(
            new(["a", "a b", "b"], new(18, 0, 0), true), null, null, Model(s_classes, 3));
        var bytes = Save(pairs);
        Assert.Contains("""{"kind":"wordAndPairCounter","unicodeVersion":"18.0.0","words":["a","a b","b"]}""",
            Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
        using var stream = new MemoryStream(bytes);
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.text-multiclass-classifier", 1, SavedTrainingData.None, bytes.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
        AssertSamePredictions(pairs, Load<ISparseMulticlassClassificationModel>(bytes), ["a b", "b a", "a x b"]);
    }

    [Theory]
    [InlineData("counts")]
    [InlineData("scales")]
    [InlineData("weights")]
    [InlineData("pairs and weights")]
    public void ALoadedClassifierPredictsTheSameBitsForManyScripts(string steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        var reference = ReferenceFile.Load("word_counts.json");
        string[] documents = [.. reference.GetProperty("documents").EnumerateArray().Select(item => item.GetString()!)];

        // The labels differ only in case, in a space or in how an accent is written, and JSON must escape some of them.
        var classes = new ClassLabels("b", "B", " b", "e\u0301", "\u00e9", "\"\\\n");
        string[] targets = [.. documents.Select((_, row) => classes.Labels[row * 5 % classes.Count])];
        Assert.Equal(classes.Count, targets.Distinct().Count());
        var start = TextPipeline.Start(steps.StartsWith("pairs", StringComparison.Ordinal)
            ? Transforms.CountWordsAndPairs(minDocuments: 1) : Transforms.CountWords());
        start = steps == "scales" ? start.Then(Transforms.ScaleSparse())
            : steps.EndsWith("weights", StringComparison.Ordinal) ? start.Then(Transforms.WeightWords()) : start;
        var pipeline = start.Then(Classifiers.MultinomialLogistic(classes, 0.3)).Fit(documents, targets, cancellationToken: Token);
        var bytes = Save(pipeline);
        var loaded = Load<ISparseMulticlassClassificationModel>(bytes);
        Assert.IsType<MultinomialLogisticClassificationModel>(loaded.Model);
        Assert.Equal(classes.Labels, loaded.Classes.Labels);
        Assert.Equal(pipeline.WordCounter.Words, loaded.WordCounter.Words);
        Assert.Equal(pipeline.WordCounter.IncludesPairs, loaded.WordCounter.IncludesPairs);
        Assert.Equal(pipeline.Scaler?.Scales.ToArray(), loaded.Scaler?.Scales.ToArray());
        Assert.Equal(pipeline.Weighter?.Weights.ToArray(), loaded.Weighter?.Weights.ToArray());
        AssertSamePredictions(pipeline, loaded, [.. documents, "", "zzz unseen", "STRASSE the ΟΔΟΣ"]);
        Assert.Equal(bytes, Save(loaded));
    }

    [Fact]
    public void ALoadedTieGoesToTheClassDeclaredFirst()
    {
        // Every score is zero, whatever the words are.
        foreach (var classes in new ClassLabels[] { new("z", "a", "m"), new("m", "z", "a") })
        {
            var tied = new FittedTextMulticlassClassificationPipeline<MultinomialLogisticClassificationModel>(Words("café", "the"),
                null, null, new(classes, new double[3], new double[2], new double[6], 3, 4, 1e-9));
            var loaded = Load<MultinomialLogisticClassificationModel>(Save(tied));
            Assert.All(Values(loaded.PredictProbabilities(s_queries)), p => Assert.Equal(1.0 / 3, p, 1e-15));
            Assert.All(loaded.PredictLabels(s_queries), label => Assert.Equal(classes.Labels[0], label));
        }
    }

    // The word, the place in the file, the field and its new value. No value removes the field.
    [Theory]
    [InlineData("UnknownVersion", "", "version", "2")]
    [InlineData("UnknownField", "", "labelRule", "1")]
    [InlineData("MissingField", "", "classes", "")]
    [InlineData("MissingField", "", "tieRule", "")]
    [InlineData("InvalidValue", "", "tieRule", "\"lastDeclared\"")]
    [InlineData("RepeatedKey", "", "classes", "[\"low\",\"high\",\"low\"]")]
    [InlineData("InvalidValue", "", "classes", "[\"low\"]")]
    [InlineData("InvalidValue", "", "classes", "[\"low\",\" \",\"high\"]")]
    [InlineData("InvalidValue", "", "classes", "[1,2,3]")]
    [InlineData("DimensionMismatch", "", "classes", "[\"low\",\"high\"]")]
    [InlineData("DimensionMismatch", "", "classes", "[\"low\",\"Mid é\",\"high\",\"top\"]")]
    [InlineData("DimensionMismatch", "", "features", "3")]
    [InlineData("InvalidValue", "steps/0", "words", "[\"the\",\"café\"]")]
    [InlineData("UnknownStep", "steps/1", "kind", "\"standardizer\"")]
    [InlineData("UnknownStep", "steps/2", "kind", "\"logistic\"")]
    [InlineData("UnknownStep", "steps/2", "kind", "\"classShares\"")]
    [InlineData("InvalidReference", "steps/2", "slopes", "{\"array\":\"other\"}")]
    [InlineData("InvalidValue", "steps/2", "penalty", "0")]
    public void AChangedManifestFailsWithItsWord(string word, string path, string field, string json)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(json);
        var (manifest, arrays) = Parts(Save(Small(null, new([2, 0.5]))));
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

        var bytes = Raw(manifest.ToJsonString(), [.. arrays.Values]);
        AssertWord(word, () => Load<ISparseMulticlassClassificationModel>(bytes));
    }

    [Fact]
    public void AnErrorDoesNotRepeatALabel()
    {
        var (manifest, arrays) = Parts(Save(Small(null, null)));
        manifest["content"]!["classes"] = new JsonArray("Ann Smith", "high", "Ann Smith");
        var bytes = Raw(manifest.ToJsonString(), [.. arrays.Values]);
        var error = Assert.Throws<FormatException>(() => Load<ISparseMulticlassClassificationModel>(bytes));
        Assert.Contains("classes[2]", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Smith", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""[{"kind":"wordCounter"}]""")]
    [InlineData("""[{"kind":"multinomialLogistic"}]""")]
    [InlineData("""[{"kind":"sparseScaler"},{"kind":"multinomialLogistic"}]""")]
    [InlineData("""[{"kind":"wordCounter"},{"kind":"wordWeighter"}]""")]
    [InlineData("""[{"kind":"wordCounter"},{"kind":"wordAndPairCounter"},{"kind":"multinomialLogistic"}]""")]
    [InlineData("""[{"kind":"sparseScaler"},{"kind":"wordCounter"},{"kind":"multinomialLogistic"}]""")]
    [InlineData("""[{"kind":"wordCounter"},{"kind":"sparseScaler"},{"kind":"wordWeighter"},{"kind":"multinomialLogistic"}]""")]
    [InlineData("""[{"kind":"wordCounter"},{"kind":"multinomialLogistic"},{"kind":"multinomialLogistic"}]""")]
    public void OtherOrdersOfTheStepsFail(string steps) => AssertWord("UnsupportedContent",
        () => Load<ISparseMulticlassClassificationModel>(Wrap("none", Start[..^1] + steps + "}", [])));

    [Fact]
    public void EachLoadAcceptsOnlyItsOwnFormatAndModel()
    {
        var bytes = Save(Small(null, new([2, 0.5])));
        AssertWord("UnsupportedContent", () => Load<OtherModel>(bytes));
        Action<Stream>[] others =
        [
            stream => TextPipeline.Load<ISparseRegressionModel>(stream),
            stream => TextPipeline.LoadClassifier<ISparseBinaryClassificationModel>(stream),
            stream => SparsePipeline.LoadClassifier<ISparseBinaryClassificationModel>(stream),
            stream => Pipeline.LoadMulticlassClassifier<IMulticlassClassificationModel>(stream),
            stream => MultinomialLogisticClassificationModel.Load(stream),
        ];
        Assert.All(others, load => AssertWord("UnknownFormat", () => load(new MemoryStream(bytes))));

        string[] documents = ["red", "blue", "red", "blue"];
        var binary = TextPipeline.Start(Transforms.CountWords()).Then(Classifiers.Logistic(1))
            .Fit(documents, [1, 0, 1, 0], cancellationToken: Token);
        AssertWord("UnknownFormat", () => Load<ISparseMulticlassClassificationModel>(SaveWith(binary.Save)));
        AssertWord("UnknownFormat", () =>
            Load<ISparseMulticlassClassificationModel>(SaveWith(Small(null, null).Model.Save)));

        // The words are not a step of the format for numerical features, whatever a file calls itself.
        var (manifest, arrays) = Parts(bytes);
        manifest["content"]!["format"] = "axiotypic.multiclass-classifier";
        var renamed = Raw(manifest.ToJsonString(), [.. arrays.Values]);
        AssertWord("UnknownStep", () =>
            Pipeline.LoadMulticlassClassifier<IMulticlassClassificationModel>(new MemoryStream(renamed)));

        (manifest, arrays) = Parts(bytes);
        manifest["trainingData"] = "derived";
        AssertWord("InvalidValue", () =>
            Load<ISparseMulticlassClassificationModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));
    }

    [Fact]
    public void WhatCannotBeSavedWritesNothing()
    {
        var pipeline = Small(null, null);
        AssertForeseesTrainingData(SavedTrainingData.None, pipeline.TryGetSavedTrainingData, pipeline.Save);
        var model = pipeline.Model;
        AssertNoBytes("DimensionMismatch. ", Pipeline(Words("a", "b", "c"), null, null, model).Save);
        AssertNoBytes("DimensionMismatch. ", Pipeline(Words("a", "b", "c"), null, new([1, 1]), model).Save);
        AssertNoBytes("DimensionMismatch. ", Pipeline(Words("a", "b"), null, new([1, 1, 1]), model).Save);
        AssertNoBytes("DimensionMismatch. ", Pipeline(Words("a", "b"), new([1, 1, 1]), null, model).Save);
        AssertNoBytes("InvalidText. ", Pipeline(Words("a", "b"), null, null, Model(new("low", "\ud83d", "high"), 2)).Save);

        var other = Pipeline(Words("a", "b"), null, null, new OtherModel());
        AssertNoBytes("UnknownStep. ", other.Save);
        Assert.Throws<NotSupportedException>(() => other.TrainingData);
        AssertHasNoSavedForm(other.TryGetSavedTrainingData);
        Assert.Throws<ArgumentNullException>("destination", () => Small(null, null).Save(null!));
        Assert.Throws<ArgumentNullException>("source", () =>
            TextPipeline.LoadMulticlassClassifier<ISparseMulticlassClassificationModel>(null!));

        static FittedTextMulticlassClassificationPipeline<TModel> Pipeline<TModel>(FittedWordCounter words,
            FittedWordWeighter? weighter, FittedSparseScaler? scaler, TModel model)
            where TModel : ISparseMulticlassClassificationModel => new(words, weighter, scaler, model);
    }

    [Fact]
    public void SaveAndLoadApplyTheLimitsAndLeaveTheStreamOpen()
    {
        var pipeline = Small(null, new([2, 0.5]));
        var bytes = Save(pipeline);
        foreach (var limits in new SavedFileLimits[]
        {
            new() { MaxFileBytes = bytes.Length - 1 },
            new() { MaxManifestBytes = 64 },
            new() { MaxArrays = 4 },
        })
        {
            AssertNoBytes("LimitExceeded. ", (stream, _) => pipeline.Save(stream, limits));
            AssertWord("LimitExceeded", () => TextPipeline.LoadMulticlassClassifier<ISparseMulticlassClassificationModel>(
                new MemoryStream(bytes), limits));
        }

        using var stream = new MemoryStream();
        pipeline.Save(stream);
        stream.Position = 0;
        AssertSamePredictions(pipeline,
            TextPipeline.LoadMulticlassClassifier<MultinomialLogisticClassificationModel>(stream), s_queries);
        Assert.Equal(bytes.Length, stream.Position);
    }

    [Fact]
    public void ACutOrChangedFileFails()
    {
        var bytes = Save(Small(null, new([2, 0.5])));
        for (var length = 0; length < bytes.Length; length++)
        {
            AssertWord("Truncated", () => Load<ISparseMulticlassClassificationModel>(bytes[..length]));
        }

        AssertWord("TrailingData", () => Load<ISparseMulticlassClassificationModel>([.. bytes, 0]));
        for (var i = 0; i < bytes.Length; i++)
        {
            var changed = bytes.ToArray();
            changed[i] ^= 1;
            Assert.Throws<FormatException>(() => Load<ISparseMulticlassClassificationModel>(changed));
        }
    }

    private static FittedTextMulticlassClassificationPipeline<MultinomialLogisticClassificationModel> Small(
        FittedWordWeighter? weighter, FittedSparseScaler? scaler) => new(Words("café", "the"), weighter, scaler,
            new(s_classes, [0.5, 0, -1], [1, -1], [1, 0, 0, 2, -1, 0.5], 3, 4, 1e-9));

    private static MultinomialLogisticClassificationModel Model(ClassLabels classes, int features) => new(classes, [0.5, 0, -1],
        new double[features], [.. Enumerable.Range(0, classes.Count * features).Select(i => (double)(i * i % 7))], 3, 4, 1e-9);

    private static FittedWordCounter Words(params string[] words) => new(words, new(18, 0, 0));

    private static double[] Values(Tensor<double> tensor)
    {
        var values = new double[(int)tensor.FlattenedLength];
        tensor.FlattenTo(values);
        return values;
    }

    private static void AssertSamePredictions<TExpected, TActual>(
        FittedTextMulticlassClassificationPipeline<TExpected> expected,
        FittedTextMulticlassClassificationPipeline<TActual> actual, string[] documents)
        where TExpected : ISparseMulticlassClassificationModel where TActual : ISparseMulticlassClassificationModel
    {
        AssertSameBits(Values(expected.PredictProbabilities(documents)), Values(actual.PredictProbabilities(documents)));
        Assert.Equal(expected.PredictLabels(documents), actual.PredictLabels(documents));
    }

    private static void AssertNoBytes(string start, Action<Stream, SavedFileLimits?> save)
    {
        using var stream = new MemoryStream();
        var error = Assert.Throws<NotSupportedException>(() => save(stream, null));
        Assert.StartsWith(start, error.Message, StringComparison.Ordinal);
        Assert.Equal(0, stream.Length);
    }

    private static byte[] Save<TModel>(FittedTextMulticlassClassificationPipeline<TModel> pipeline)
        where TModel : ISparseMulticlassClassificationModel => SaveWith(pipeline.Save);

    private static byte[] SaveWith(Action<Stream, SavedFileLimits?> save)
    {
        using var stream = new MemoryStream();
        save(stream, null);
        return stream.ToArray();
    }

    private static FittedTextMulticlassClassificationPipeline<TModel> Load<TModel>(byte[] bytes)
        where TModel : ISparseMulticlassClassificationModel
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return TextPipeline.LoadMulticlassClassifier<TModel>(stream);
    }

    // An application's own model, which has no saved form.
    private sealed class OtherModel : ISparseMulticlassClassificationModel
    {
        public int FeatureCount => 2;

        public ClassLabels Classes => s_classes;

        public Tensor<double> PredictProbabilities(Numerics.LinearAlgebra.SparseMatrix<double> features) =>
            throw new NotSupportedException();

        public void PredictProbabilitiesInto(Numerics.LinearAlgebra.SparseMatrix<double> features, Span<double> destination) =>
            throw new NotSupportedException();

        public string[] PredictLabels(Numerics.LinearAlgebra.SparseMatrix<double> features) =>
            throw new NotSupportedException();
    }
}
