// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Text.Json.Nodes;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning;

/// <summary>Covers the words of a saved file. <see cref="SavedSparsePipelineTests"/> covers the steps after them, which use
/// the same code.</summary>
public sealed class SavedTextPipelineTests
{
    // Version 1 of the format, written out by hand. Every later version of the library must still read it.
    private const string Start =
        """{"format":"axiotypic.text-pipeline","version":1,"features":2,"elementType":"float64","steps":[""";

    private const string WordsStep = """{"kind":"wordCounter","unicodeVersion":"18.0.0","words":["café","the"]},""";

    private const string ScalerStep = """{"kind":"sparseScaler","scales":{"array":"scales"}},""";

    private const string RidgeStep =
        """{"kind":"sparseRidge","penalty":3,"intercept":2.5,"interceptExponent":0,"slopes":{"array":"slopes"}""" +
        ""","slopeExponent":0,"iterations":4,"errorBound":1E-09}]}""";

    private static readonly SavedArray s_scales = Vector("scales", 2, 0.5);

    private static readonly SavedArray s_slopes = Vector("slopes", 0.5, -1);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheStartOfAFileSaysWhatItHolds()
    {
        var bytes = Wrap("none", Start + WordsStep + ScalerStep + RidgeStep, [s_scales, s_slopes]);
        using var stream = new MemoryStream(bytes);
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.text-pipeline", 1, SavedTrainingData.None, bytes.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
    }

    [Fact]
    public void AFileHasTheDocumentedText()
    {
        var scaled = Pipeline(new FittedSparseScaler([2, 0.5]));
        var expected = Wrap("none", Start + WordsStep + ScalerStep + RidgeStep, [s_scales, s_slopes]);
        Assert.Equal(expected, Save(scaled));
        Assert.Equal(SavedTrainingData.None, scaled.TrainingData);
        AssertForeseesTrainingData(SavedTrainingData.None, scaled.TryGetSavedTrainingData, scaled.Save);
        var loaded = Load<SparseRidgeRegressionModel>(expected);
        Assert.Equal(["café", "the"], loaded.WordCounter.Words);
        Assert.Equal([2, 0.5], loaded.Scaler!.Scales);

        // 2.5 + 0.5 × 1 / 2 − 1 × 2 / 0.5
        Assert.Equal([-1.25, 2.5], loaded.Predict(["The CAFE\u0301, the bird", ""]));
        Assert.Equal(expected, Save(loaded));

        expected = Wrap("none", Start + WordsStep + RidgeStep, [s_slopes]);
        Assert.Equal(expected, Save(Pipeline(null)));
        loaded = Load<SparseRidgeRegressionModel>(expected);
        Assert.Null(loaded.Scaler);
        Assert.Equal([1], loaded.Predict(["The café, the bird"]));
        Assert.Equal(expected, Save(loaded));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALoadedPipelinePredictsTheSameBits(bool scale)
    {
        var reference = ReferenceFile.Load("word_counts.json");
        string[] documents = [.. reference.GetProperty("documents").EnumerateArray().Select(item => item.GetString()!)];
        var start = TextPipeline.Start(Transforms.CountWords());
        var pipeline = (scale ? start.Then(Transforms.ScaleSparse()) : start).Then(Regressors.SparseRidge(0.3))
            .Fit(documents, ReferenceFile.Doubles(reference.GetProperty("targets")), cancellationToken: Token);
        var loaded = Load<ISparseRegressionModel>(Save(pipeline));
        Assert.Equal(pipeline.WordCounter.Words, loaded.WordCounter.Words);
        Assert.Equal(WordCounter.CurrentUnicodeVersion, loaded.WordCounter.UnicodeVersion);
        Assert.IsType<SparseRidgeRegressionModel>(loaded.Model);
        AssertSameBits(pipeline.Predict(documents), loaded.Predict(documents));
    }

    [Theory]
    [InlineData("DimensionMismatch", """["a"]""")]
    [InlineData("DimensionMismatch", """["a","b","c"]""")]
    [InlineData("InvalidValue", "[1,2]")]
    [InlineData("InvalidValue", """{"a":1,"b":2}""")]
    [InlineData("MissingField", null)]
    // Out of order, and twice.
    [InlineData("InvalidValue", """["b","a"]""")]
    [InlineData("InvalidValue", """["a","a"]""")]
    // No document could contain any of these.
    [InlineData("InvalidValue", """["","a"]""")]
    [InlineData("InvalidValue", """["A","b"]""")]
    [InlineData("InvalidValue", """["a","b c"]""")]
    [InlineData("InvalidValue", """["a","b "]""")]
    [InlineData("InvalidValue", """["a","e\u0301"]""")]
    [InlineData("InvalidText", """["a","b\ud801"]""")]
    public void AnInvalidListOfWordsFailsWithItsWord(string word, string? words)
    {
        var step = words is null ? """{"kind":"wordCounter","unicodeVersion":"18.0.0"},"""
            : $$"""{"kind":"wordCounter","unicodeVersion":"18.0.0","words":{{words}}},""";
        var bytes = Wrap("none", Start + step + RidgeStep, [s_slopes]);
        AssertWord(word, () => Load<ISparseRegressionModel>(bytes));
    }

    [Fact]
    public void AFileKeepsTheUnicodeVersionOfItsWords()
    {
        // Another version of Unicode does not stop a load, and a second save does not replace it.
        var older = Start + WordsStep.Replace("18.0.0", "9.0.0", StringComparison.Ordinal) + RidgeStep;
        var bytes = Wrap("none", older, [s_slopes]);
        var loaded = Load<SparseRidgeRegressionModel>(bytes);
        Assert.Equal(new Version(9, 0, 0), loaded.WordCounter.UnicodeVersion);
        Assert.NotEqual(WordCounter.CurrentUnicodeVersion, loaded.WordCounter.UnicodeVersion);
        Assert.Equal(bytes, Save(loaded));

        // A word that is not valid now can come from that difference, so the error names both versions.
        bytes = Wrap("none", older.Replace("\"the\"", "\"THE\"", StringComparison.Ordinal), [s_slopes]);
        var error = Assert.Throws<FormatException>(() => Load<SparseRidgeRegressionModel>(bytes));
        Assert.Contains($"Unicode {WordCounter.CurrentUnicodeVersion}, not 9.0.0", error.Message, StringComparison.Ordinal);
        Assert.Contains("words[1]", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("MissingField", "")]
    [InlineData("InvalidValue", "\"unicodeVersion\":18,")]
    [InlineData("InvalidValue", "\"unicodeVersion\":null,")]
    [InlineData("InvalidValue", "\"unicodeVersion\":\"\",")]
    [InlineData("InvalidValue", "\"unicodeVersion\":\"18\",")]
    [InlineData("InvalidValue", "\"unicodeVersion\":\"18.0\",")]
    [InlineData("InvalidValue", "\"unicodeVersion\":\"18.0.0.0\",")]
    [InlineData("InvalidValue", "\"unicodeVersion\":\"018.0.0\",")]
    [InlineData("InvalidValue", "\"unicodeVersion\":\" 18.0.0\",")]
    [InlineData("InvalidValue", "\"unicodeVersion\":\"-1.0.0\",")]
    public void AnInvalidUnicodeVersionFailsWithItsWord(string word, string field)
    {
        var step = $$"""{"kind":"wordCounter",{{field}}"words":["a","b"]},""";
        AssertWord(word, () => Load<ISparseRegressionModel>(Wrap("none", Start + step + RidgeStep, [s_slopes])));
    }

    [Theory]
    [InlineData("UnsupportedContent", "[]")]
    [InlineData("UnsupportedContent", """[{"kind":"wordCounter"}]""")]
    [InlineData("UnsupportedContent", """[{"kind":"sparseRidge"}]""")]
    [InlineData("UnsupportedContent", """[{"kind":"sparseScaler"},{"kind":"sparseRidge"}]""")]
    [InlineData("UnsupportedContent", """[{"kind":"wordCounter"},{"kind":"sparseScaler"}]""")]
    [InlineData("UnsupportedContent", """[{"kind":"wordCounter"},{"kind":"wordCounter"},{"kind":"sparseRidge"}]""")]
    [InlineData("UnsupportedContent", """[{"kind":"sparseScaler"},{"kind":"wordCounter"},{"kind":"sparseRidge"}]""")]
    [InlineData("UnknownStep", """[{"kind":"wordCounter"},{"kind":"ridge"}]""")]
    public void OtherStepsFail(string word, string steps) =>
        AssertWord(word, () => Load<ISparseRegressionModel>(Wrap("none", Start[..^1] + steps + "}", [])));

    [Fact]
    public void EachLoadRefusesTheOtherFormats()
    {
        var text = Save(Pipeline(null));
        AssertWord("UnknownFormat", () => SparsePipeline.Load<ISparseRegressionModel>(new MemoryStream(text)));
        AssertWord("UnknownFormat", () => SparseRidgeRegressionModel.Load(new MemoryStream(text)));
        AssertWord("UnknownFormat", () => MachineLearning.Pipeline.Load<IRegressionModel>(new MemoryStream(text)));

        using var sparse = new MemoryStream();
        Pipeline(null).Model.Save(sparse);
        AssertWord("UnknownFormat", () => Load<ISparseRegressionModel>(sparse.ToArray()));

        // A sparse pipeline has no word counter.
        var (manifest, arrays) = Parts(text);
        manifest["content"]!["format"] = "axiotypic.sparse-pipeline";
        AssertWord("UnknownStep", () =>
            SparsePipeline.Load<ISparseRegressionModel>(new MemoryStream(Raw(manifest.ToJsonString(), [.. arrays.Values]))));

        manifest["content"]!["format"] = "axiotypic.text-pipeline";
        manifest["content"]!["version"] = 4;
        AssertWord("UnknownVersion", () => Load<ISparseRegressionModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));
    }

    [Fact]
    public void WhatCannotBeSavedWritesNothing()
    {
        var pipeline = Pipeline(null);
        AssertNotSaved("DimensionMismatch. ", new FittedTextPipeline<SparseRidgeRegressionModel>(
            new FittedWordCounter(["a", "b", "c"], new(18, 0, 0)), null, pipeline.Model));
        AssertNotSaved("LimitExceeded. ", pipeline, new() { MaxManifestBytes = 64 });

        var scaled = SparsePipeline.Start(Transforms.ScaleSparse()).Then(Regressors.SparseRidge(1));
        var nested = TextPipeline.Start(Transforms.CountWords()).Then(scaled)
            .Fit(["a", "b"], [1, 2], cancellationToken: Token);
        AssertNotSaved("UnknownStep. ", nested);
        Assert.Throws<NotSupportedException>(() => nested.TrainingData);
        AssertHasNoSavedForm(nested.TryGetSavedTrainingData);

        static void AssertNotSaved<TModel>(string start, FittedTextPipeline<TModel> pipeline, SavedFileLimits? limits = null)
            where TModel : ISparseRegressionModel
        {
            using var stream = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => pipeline.Save(stream, limits));
            Assert.StartsWith(start, error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }
    }

    [Fact]
    public void AnErrorDoesNotRepeatAWord()
    {
        var (manifest, arrays) = Parts(Save(Pipeline(null)));
        manifest["content"]!["steps"]![0]!["words"] = new JsonArray("Smith", "the");
        var error = Assert.Throws<FormatException>(
            () => Load<ISparseRegressionModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));
        Assert.DoesNotContain("Smith", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("words[0]", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    public void ChangedNumbersGiveNoOtherException(ulong seed)
    {
        // Change random bytes of the manifest or of the arrays, then add a correct checksum.
        var random = new Philox(seed);
        byte[][] files = [Save(Pipeline(null)), Save(Pipeline(new FittedSparseScaler([2, 0.5])))];
        var loads = 0;
        for (var round = 0; round < 3000; round++)
        {
            var bytes = files[round % 2].ToArray();
            var arrays = bytes.Length - 32 - (2 * (1 + (round % 2)) * sizeof(double));
            var start = random.NextDouble() < 0.5 ? arrays : 8 + (int)BinaryPrimitives.ReadInt64LittleEndian(bytes);
            Change(bytes, start, 1 + (round % 3), random);
            FittedTextPipeline<ISparseRegressionModel> loaded;
            try
            {
                loaded = Load<ISparseRegressionModel>(bytes);
            }
            catch (FormatException)
            {
                continue;
            }

            loads++;
            var error = Record.Exception(() => loaded.Predict(["The café, the bird", ""]));
            Assert.True(error is null or OverflowException, error?.ToString());
        }

        // Most changes to the manifest make it invalid, and most changes to a number do not.
        Assert.InRange(loads, 500, 2500);
    }

    private static FittedTextPipeline<SparseRidgeRegressionModel> Pipeline(FittedSparseScaler? scaler) =>
        new(new FittedWordCounter(["café", "the"], new(18, 0, 0)), scaler, new(2.5, 0, [0.5, -1], 0, 3, 4, 1e-9));

    private static byte[] Save<TModel>(FittedTextPipeline<TModel> pipeline) where TModel : ISparseRegressionModel
    {
        using var stream = new MemoryStream();
        pipeline.Save(stream);
        return stream.ToArray();
    }

    private static FittedTextPipeline<TModel> Load<TModel>(byte[] bytes) where TModel : ISparseRegressionModel
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return TextPipeline.Load<TModel>(stream);
    }
}
