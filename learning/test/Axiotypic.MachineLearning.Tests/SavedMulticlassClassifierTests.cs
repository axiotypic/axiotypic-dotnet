// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Numerics.Tensors;
using System.Text.Json;
using System.Text.Json.Nodes;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning;

// SavedClassifierTests covers the parts of a file that the two formats share.
public sealed class SavedMulticlassClassifierTests
{
    // Version 1 of the format, written out by hand. Every later version of the library must still read it.
    private const string Start =
        """{"format":"axiotypic.multiclass-classifier","version":1,"features":2,"elementType":"float64","classes":""" +
        """["low","Mid é","high"],"tieRule":"firstDeclared","steps":[""";

    private const string StandardizerStep =
        """{"kind":"standardizer","means":{"array":"means"},"scales":{"array":"scales"}},""";

    private const string LogisticStep =
        """{"kind":"multinomialLogistic","penalty":3,"centerScores":{"array":"centerScores"},"centers":{"array":"centers"}""" +
        ""","slopes":{"array":"slopes"},"iterations":4,"errorBound":1E-09}]}""";

    private const string SharesStep = """{"kind":"classShares","shares":{"array":"shares"}}]}""";

    private static readonly ClassLabels s_classes = new("low", "Mid é", "high");

    private static readonly JsonElement s_problems = ReferenceFile.Load("multinomial.json").GetProperty("problems");

    // Each has classes, a penalty, two columns of features, a class position for each row and new rows.
    private static readonly Dictionary<string, (ClassLabels Classes, double Penalty, double[] X, int[] Y, double[] Queries)>
        s_examples = new()
        {
            ["ordinary"] = (s_classes, 0.1, [0.1, 1.7, 0.4, 0, 1.9, 0.8, 0, 0.6, -1.3, 0.2], [0, 1, 2, 0, 1],
                [0.5, 0.5, 0, 0, 1e-300, 0, -3, 1e10]),

            // The labels differ only in case, in a space or in how an accent is written, and JSON must escape some of them.
            ["labels"] = (new("a", "A", " a", "e\u0301", "\u00e9", "\"b\\\n", "\ud83d\ude00"), 1,
                [1, 9, 2, 7, 3, 8, 4, 1, 5, 2, 6, 4, 7, 3], [6, 5, 4, 3, 2, 1, 0], [1, 1, 9, 9, 4, 4]),

            // The intercepts are far larger than any score.
            ["years"] = (new("B", "A"), 0.01, [2001, 0.1, 2002, 0, 2003, 0.4, 2004, 0, 2005, 0.3], [0, 0, 1, 0, 1],
                [2003.5, 0.2, 2030, 0, 0, 0]),
            ["constant and empty columns"] = (s_classes, 2, [0.1, 0, 0.1, 0, 0.1, 0], [2, 1, 0], [0.1, 0, 5, 5]),

            // Each product overflows, and the difference of two sums does not.
            ["large rows"] = (s_classes, 0.001, [2, 0, 0, 2, -2, 0, 0, -2], [1, 0, 2, 1],
                [1.7e308, 1.69e308, -1.7e308, -1.69e308, 1.7e308, -1.7e308]),
        };

    public static TheoryData<string> Examples => [.. s_examples.Keys];

    public static TheoryData<string> Problems => ReferenceFile.Names(s_problems);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void APipelineHasTheDocumentedText()
    {
        var expected = Wrap("none", Start + StandardizerStep + LogisticStep,
            [Vector<double>("means", 10, 20), Vector("scales", 2, 0.5), .. SmallArrays()]);
        var pipeline = SmallPipeline();
        Assert.Equal(expected, Save(pipeline.Save));
        Assert.Equal(SavedTrainingData.None, pipeline.TrainingData);
        AssertForeseesTrainingData(SavedTrainingData.None, pipeline.TryGetSavedTrainingData, pipeline.Save);

        var loaded = LoadPipeline<MultinomialLogisticClassificationModel>(expected);
        Assert.Equal([10, 20], loaded.Standardizer.Means.ToArray());
        Assert.Equal([2, 0.5], loaded.Standardizer.Scales.ToArray());
        Assert.Equal((s_classes, SavedTrainingData.None), (loaded.Classes, loaded.TrainingData));
        AssertSmallModel(loaded.Model);

        // The standardized rows are (2, 1) and (1, −1). The first is (1, 2) from the centers, so its scores are
        // 0.25 + 0.5 + 4, −1 − 1.5 and 0.75 + 1 − 4. The second is at the centers.
        double[][] scores = [[4.75, -2.5, -2.25], [0.25, -1, 0.75]];
        var probabilities = loaded.PredictProbabilities(Dense(14, 20.5, 12, 19.5)).ToArray();
        for (var row = 0; row < 2; row++)
        {
            var total = scores[row].Sum(Math.Exp);
            for (var k = 0; k < 3; k++)
            {
                Assert.Equal(Math.Exp(scores[row][k]) / total, probabilities[(3 * row) + k], 1e-15);
            }
        }

        Assert.Equal(["low", "high"], loaded.PredictLabels(Dense(14, 20.5, 12, 19.5)));
        Assert.Throws<ArgumentException>("features", () => loaded.PredictLabels(Tensor.Create<double>([1, 2, 3], [1, 3])));
    }

    [Fact]
    public void AModelAloneHasTheDocumentedText()
    {
        var expected = Wrap("none", Start + LogisticStep, SmallArrays());
        Assert.Equal(expected, Save(SmallModel().Save));
        Assert.Equal(SavedTrainingData.None, SmallModel().TrainingData);
        var loaded = LoadAlone(expected);
        AssertSmallModel(loaded);
        Assert.Equal(SavedTrainingData.None, loaded.TrainingData);
    }

    [Fact]
    public void ABaselineInAPipelineHasTheDocumentedText()
    {
        var expected = Wrap("none", Start + StandardizerStep + SharesStep,
            [Vector<double>("means", 10, 20), Vector("scales", 2, 0.5), Vector("shares", 0.5, 0.125, 0.375)]);
        var pipeline = new FittedMulticlassClassificationPipeline<ClassShareClassificationModel>(Scales(),
            new ClassShareClassificationModel(2, s_classes, [0.5, 0.125, 0.375]));
        Assert.Equal(expected, Save(pipeline.Save));
        var loaded = LoadPipeline<ClassShareClassificationModel>(expected);
        Assert.Equal([0.5, 0.125, 0.375], loaded.Model.Shares);
        Assert.Equal([0.5, 0.125, 0.375, 0.5, 0.125, 0.375], loaded.PredictProbabilities(Dense(1, 2, 3, 4)).ToArray());
        Assert.Equal(["low"], loaded.PredictLabels(Dense(0, 0)));
    }

    [Theory]
    [InlineData("pipeline")]
    [InlineData("alone")]
    [InlineData("shares")]
    public void TheStartOfAFileSaysWhatItHolds(string name)
    {
        using var stream = new MemoryStream(File(name));
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.multiclass-classifier", 1, SavedTrainingData.None, stream.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void ALoadedModelPredictsTheSameBits(string name)
    {
        var (classes, penalty, x, y, queries) = s_examples[name];
        CheckAll(classes, penalty, Dense(x), [.. y.Select(position => classes.Labels[position])], Dense(queries));
    }

    [Theory]
    [MemberData(nameof(Problems))]
    public void AReferenceProblemPredictsTheSameBits(string name)
    {
        var json = ReferenceFile.Find(s_problems, name);
        var classes = new ClassLabels([.. Enumerable.Range(0, json.GetProperty("classes").GetInt32()).Select(k => $"class {k}")]);
        string[] targets = [.. json.GetProperty("targets").EnumerateArray().Select(target => classes.Labels[target.GetInt32()])];
        var x = Tensor.Create(ReferenceFile.Doubles(json.GetProperty("features")),
            [targets.Length, json.GetProperty("columns").GetInt32()]);
        CheckAll(classes, json.GetProperty("penalty").GetDouble(), x, targets, x);
    }

    [Fact]
    public void ALoadedModelGivesATieToTheClassDeclaredFirst()
    {
        // Two classes are equal at every row, and another order of them gives the other label.
        foreach (string[] labels in new string[][] { ["c", "b", "a"], ["c", "a", "b"] })
        {
            var model = new MultinomialLogisticClassificationModel(new(labels), [-2, 1, 1], [0, 0], [-1, 0, 0.5, 0, 0.5, 0], 1, 0, 0);
            var loaded = LoadAlone(Save(model.Save));
            var probabilities = loaded.PredictProbabilities(Dense(3, 0, 0.1, 5));
            Assert.Equal(probabilities[0, 1], probabilities[0, 2]);
            Assert.Equal([labels[1], labels[1]], loaded.PredictLabels(Dense(3, 0, 0.1, 5)));
            var shares = LoadPipeline<IMulticlassClassificationModel>(Save(
                new FittedMulticlassClassificationPipeline<ClassShareClassificationModel>(Scales(),
                    new ClassShareClassificationModel(2, new(labels), [0.2, 0.4, 0.4])).Save));
            Assert.Equal([labels[1]], shares.PredictLabels(Dense(0, 0)));
        }
    }

    [Fact]
    public void TheWinnerOfASearchCanBeSaved()
    {
        double[] x = [1, 5, 2, 3, 3, 8, 4, 1, 5, 9, 6, 2, 7, 6, 8, 4, 9, 7];
        int[] positions = [0, 0, 1, 0, 1, 1, 2, 1, 2];
        string[] y = [.. positions.Select(position => s_classes.Labels[position])];
        double[] penalties = [10, 0.5];
        var plans = penalties.Select(penalty =>
            Pipeline.Start(Transforms.Standardize()).Then(Classifiers.MultinomialLogistic(s_classes, penalty))).ToArray();
        var selection = Validation.SelectBest(new ValidationScores(ValidationScore.LogLoss), plans, Dense(x), y,
            Splits.StratifiedKFold(2, y), null, Token);
        AssertSame(selection.Model,
            LoadPipeline<MultinomialLogisticClassificationModel>(Save(selection.Model.Save)), Dense(x));
    }

    [Fact]
    public void LoadChecksWhatTheFileHolds()
    {
        var (pipeline, alone, shares) = (File("pipeline"), File("alone"), File("shares"));
        Assert.IsType<MultinomialLogisticClassificationModel>(LoadPipeline<IMulticlassClassificationModel>(pipeline).Model);
        Assert.IsType<ClassShareClassificationModel>(LoadPipeline<IMulticlassClassificationModel>(shares).Model);
        AssertStart("UnsupportedContent. The file holds a 'MultinomialLogisticClassificationModel', not a "
            + "'ClassShareClassificationModel'.", () => LoadPipeline<ClassShareClassificationModel>(pipeline));
        AssertStart("UnsupportedContent. The file holds a 'ClassShareClassificationModel', not a 'MultinomialLogistic",
            () => LoadPipeline<MultinomialLogisticClassificationModel>(shares));
        AssertStart("UnsupportedContent. The file holds a model alone. Load it with "
            + "MultinomialLogisticClassificationModel.Load.", () => LoadPipeline<IMulticlassClassificationModel>(alone));
        foreach (var bytes in new[] { pipeline, shares })
        {
            AssertStart("UnsupportedContent. The file holds a pipeline. Load it with Pipeline.LoadMulticlassClassifier.",
                () => LoadAlone(bytes));
        }

        // Neither kind of classifier reads a file of the other.
        AssertWord("UnknownFormat", () => Pipeline.LoadClassifier<IBinaryClassificationModel>(new MemoryStream(pipeline)));
        AssertWord("UnknownFormat", () => LogisticClassificationModel.Load(new MemoryStream(alone)));
        var binary = Save(Classifiers.Logistic(1).Fit(Dense(1, 2, 3, 5), [0, 1], cancellationToken: Token).Save);
        AssertWord("UnknownFormat", () => LoadAlone(binary));

        static void AssertStart(string start, Action load)
        {
            var error = Assert.Throws<FormatException>(load);
            Assert.StartsWith(start, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void WhatCannotBeSavedFailsBeforeTheFirstByte()
    {
        var start = Pipeline.Start(Transforms.Standardize());
        string[] y = [.. s_classes.Labels];
        var own = start.Then(new DistanceClassifier(s_classes)).Fit(Tensor.Create<double>([1, 2, 4], [3, 1]), y,
            cancellationToken: Token);
        AssertNotSaved("UnknownStep. The model 'DistanceModel' has no saved form.", own.Save);
        Assert.Throws<NotSupportedException>(() => own.TrainingData);
        AssertHasNoSavedForm(own.TryGetSavedTrainingData);
        var nested = start.Then(start.Then(Classifiers.MultinomialLogistic(s_classes, 1))).Fit(Dense(1, 2, 3, 5, 0, 1), y,
            cancellationToken: Token);
        AssertNotSaved("UnknownStep. ", nested.Save);
        AssertHasNoSavedForm(nested.TryGetSavedTrainingData);
        var oneVersusRest = start.Then(Classifiers.OneVersusRest(s_classes, Classifiers.Logistic(1)))
            .Fit(Dense(1, 2, 3, 5, 0, 1), y, cancellationToken: Token);
        AssertHasNoSavedForm(oneVersusRest.TryGetSavedTrainingData);
        AssertNotSaved("DimensionMismatch. ",
            new FittedMulticlassClassificationPipeline<MultinomialLogisticClassificationModel>(new([1], [1], null, null),
                SmallModel()).Save);

        // Half of a character has no form in UTF-8. Another character in its place could make two labels equal.
        var half = new MultinomialLogisticClassificationModel(new("a", "\ud83d"), [0, 0], [0], [1, -1], 1, 0, 0);
        AssertNotSaved("InvalidText. The class at position 1 has an unpaired surrogate.", half.Save);

        static void AssertNotSaved(string start, Action<Stream, SavedFileLimits?> save)
        {
            using var stream = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => save(stream, null));
            Assert.StartsWith(start, error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }
    }

    [Fact]
    public void SaveAndLoadApplyTheLimitsAndLeaveTheStreamOpen()
    {
        Check(SmallPipeline().Save,
            (stream, limits) => Pipeline.LoadMulticlassClassifier<IMulticlassClassificationModel>(stream, limits));
        Check(SmallModel().Save, (stream, limits) => MultinomialLogisticClassificationModel.Load(stream, limits));

        static void Check(Action<Stream, SavedFileLimits?> save, Action<Stream, SavedFileLimits?> load)
        {
            var bytes = Save(save);
            var limits = new SavedFileLimits { MaxFileBytes = bytes.Length - 1 };
            using var stream = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => save(stream, limits));
            Assert.StartsWith("LimitExceeded. ", error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
            AssertWord("LimitExceeded", () => load(new MemoryStream(bytes), limits));
            Assert.Throws<ArgumentNullException>("destination", () => save(null!, null));
            Assert.Throws<ArgumentNullException>("source", () => load(null!, null));

            save(stream, null);
            stream.Position = 0;
            load(stream, null);
            Assert.Equal(bytes.Length, stream.Position);
        }
    }

    [Fact]
    public void ACutOrChangedFileFails()
    {
        var bytes = File("pipeline");
        for (var length = 0; length < bytes.Length; length++)
        {
            AssertWord("Truncated", () => Load("pipeline", bytes[..length]));
        }

        AssertWord("TrailingData", () => Load("pipeline", [.. bytes, 0]));
        for (var i = 0; i < bytes.Length; i++)
        {
            var changed = bytes.ToArray();
            changed[i] ^= 1;
            Assert.Throws<FormatException>(() => Load("pipeline", changed));
        }
    }

    // The word, the file, the place in it, the field and its new value. No value removes the field.
    public static TheoryData<string, string, string, string, string> ManifestChanges => new()
    {
        { "UnknownFormat", "pipeline", "", "format", "\"axiotypic.binary-classifier\"" },
        { "UnknownVersion", "pipeline", "", "version", "2" },
        { "UnknownField", "pipeline", "", "labelRule", "1" },
        { "UnknownType", "pipeline", "", "elementType", "\"float32\"" },
        { "InvalidValue", "pipeline", "", "features", "0" },
        { "DimensionMismatch", "pipeline", "", "features", "3" },
        { "DimensionMismatch", "alone", "", "features", "1" },
        { "DimensionMismatch", "alone", "", "features", "2147483647" },
        { "MissingField", "pipeline", "", "classes", "" },
        { "InvalidValue", "pipeline", "", "classes", "3" },
        { "InvalidValue", "pipeline", "", "classes", "[]" },
        { "InvalidValue", "pipeline", "", "classes", "[\"low\"]" },
        { "InvalidValue", "pipeline", "", "classes", "[\"low\", 2, \"high\"]" },
        { "InvalidValue", "pipeline", "", "classes", "[\"low\", \" \", \"high\"]" },
        { "InvalidText", "pipeline", "", "classes", "[\"low\", \"\\ud83d\", \"high\"]" },
        { "RepeatedKey", "pipeline", "", "classes", "[\"low\", \"high\", \"low\"]" },
        { "DimensionMismatch", "pipeline", "", "classes", "[\"low\", \"high\"]" },
        { "DimensionMismatch", "alone", "", "classes", "[\"a\", \"b\", \"c\", \"d\"]" },
        { "DimensionMismatch", "shares", "", "classes", "[\"low\", \"high\"]" },
        { "MissingField", "pipeline", "", "tieRule", "" },
        { "InvalidValue", "pipeline", "", "tieRule", "\"lastDeclared\"" },
        { "InvalidValue", "pipeline", "", "tieRule", "\"FirstDeclared\"" },
        { "InvalidValue", "pipeline", "", "tieRule", "0" },
        { "UnknownStep", "pipeline", "steps/1", "kind", "\"logistic\"" },
        { "UnknownStep", "pipeline", "steps/0", "kind", "\"sparseScaler\"" },
        { "UnknownField", "pipeline", "steps/0", "extra", "1" },
        { "InvalidReference", "pipeline", "steps/0", "means", "" },
        { "UnknownField", "alone", "steps/0", "centerLogOdds", "1" },
        { "InvalidReference", "alone", "steps/0", "centerScores", "" },
        { "InvalidReference", "alone", "steps/0", "centers", "" },
        { "InvalidReference", "alone", "steps/0", "slopes", "{\"array\":\"other\"}" },
        { "MissingField", "alone", "steps/0", "penalty", "" },
        { "InvalidValue", "alone", "steps/0", "penalty", "0" },
        { "InvalidValue", "alone", "steps/0", "iterations", "-1" },
        { "InvalidValue", "alone", "steps/0", "errorBound", "-1e-9" },
        { "UnknownField", "shares", "steps/1", "extra", "1" },
        { "InvalidReference", "shares", "steps/1", "shares", "" },
    };

    [Theory]
    [MemberData(nameof(ManifestChanges))]
    public void AChangedManifestFailsWithItsWord(string word, string file, string path, string field, string json)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(json);
        var (manifest, arrays) = Parts(File(file));
        JsonNode node = manifest["content"]!;
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            node = int.TryParse(part, out var index) ? node[index]! : node[part]!;
        }

        // Replace a text by another, because a JSON node cannot hold half of a character.
        const string Marker = "\"the new value\"";
        if (json.Length == 0)
        {
            Assert.True(node.AsObject().Remove(field));
        }
        else
        {
            node[field] = JsonNode.Parse(Marker);
        }

        var text = manifest.ToJsonString().Replace(Marker, json, StringComparison.Ordinal);
        AssertWord(word, () => Load(file, Raw(text, [.. arrays.Values])));
    }

    [Fact]
    public void AnErrorDoesNotRepeatALabel()
    {
        // A label can be a name, and the message of an error can reach a log.
        var (manifest, arrays) = Parts(File("alone"));
        manifest["content"]!["classes"] = new JsonArray("Ada", "Grace", "Ada");
        var error = Assert.Throws<FormatException>(() => LoadAlone(Raw(manifest.ToJsonString(), [.. arrays.Values])));
        Assert.Equal("RepeatedKey. The label at $.content.classes[2] is the same as an earlier one.", error.Message);
    }

    [Theory]
    [InlineData("""[]""")]
    [InlineData("""[{"kind":"standardizer"}]""")]
    [InlineData("""[{"kind":"classShares"}]""")]
    [InlineData("""[{"kind":"multinomialLogistic"},{"kind":"standardizer"}]""")]
    [InlineData("""[{"kind":"multinomialLogistic"},{"kind":"multinomialLogistic"}]""")]
    [InlineData("""[{"kind":"standardizer"},{"kind":"standardizer"}]""")]
    [InlineData("""[{"kind":"standardizer"},{"kind":"multinomialLogistic"},{"kind":"classShares"}]""")]
    public void OtherOrdersOfTheStepsFail(string steps)
    {
        var manifest = Parts(File("pipeline")).Manifest;
        manifest["content"]!["steps"] = JsonNode.Parse(steps);
        var bytes = Raw(manifest.ToJsonString(), []);
        AssertWord("UnsupportedContent", () => LoadPipeline<IMulticlassClassificationModel>(bytes));
        AssertWord("UnsupportedContent", () => LoadAlone(bytes));
    }

    [Theory]
    [InlineData("derived")]
    [InlineData("rows")]
    public void TheTrainingDataValueMustMatchTheContent(string value)
    {
        foreach (var name in new[] { "pipeline", "alone", "shares" })
        {
            var (manifest, arrays) = Parts(File(name));
            manifest["trainingData"] = value;
            AssertWord("InvalidValue", () => Load(name, Raw(manifest.ToJsonString(), [.. arrays.Values])));
        }
    }

    [Fact]
    public void AnArrayWithBadValuesFailsWithItsWord()
    {
        // The slopes have one row per class, so the shape shows when they are the other way round.
        Check("DimensionMismatch", "alone", Matrix("slopes", 2, 3, 0.5, 2, -1.5, 0, 1, -2));
        Check("DimensionMismatch", "alone", Vector("slopes", 0.5, 2, -1.5, 0, 1, -2));
        Check("DimensionMismatch", "alone", Matrix("slopes", 3, 1, 0.5, -1.5, 1));
        Check("DimensionMismatch", "alone", Vector("centerScores", 0.25, -0.25));
        Check("DimensionMismatch", "alone", Vector<double>("centers", 1, -1, 0));
        Check("DimensionMismatch", "shares", Vector("shares", 0.5, 0.5));
        Check("UnknownType", "alone", Vector("centers", 1, -1));
        foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            Check("InvalidValue", "alone", Matrix("slopes", 3, 2, 0.5, 2, -1.5, 0, 1, bad));
            Check("InvalidValue", "alone", Vector("centerScores", 0.25, bad, 0.75));
            Check("InvalidValue", "alone", Vector("centers", bad, -1));
            Check("InvalidValue", "shares", Vector("shares", 0.5, bad, 0.375));
        }

        Check("InvalidValue", "pipeline", Vector("scales", 2, 0.0));
        Check("InvalidValue", "shares", Vector("shares", 0.5, 0.125, 0.37));
        Check("InvalidValue", "shares", Vector("shares", 1.5, -0.875, 0.375));

        static void Check(string word, string file, SavedArray array)
        {
            var (manifest, arrays) = Parts(File(file));
            Assert.True(arrays.ContainsKey(array.Name));
            arrays[array.Name] = array;
            AssertWord(word, () => Load(file, Raw(manifest.ToJsonString(), [.. arrays.Values])));
        }
    }

    [Theory]
    [InlineData("pipeline")]
    [InlineData("alone")]
    public void AnInterceptThatIsTooLargeCostsLittle(string file)
    {
        // As for two labels. One class alone has the large intercept.
        foreach (var slope in new[] { Math.ScaleB(1, 1000), 1, Math.ScaleB(1, -10) })
        {
            foreach (var center in new[] { Math.ScaleB(1, 1023), double.MinValue })
            {
                var (manifest, arrays) = Parts(File(file));
                arrays["centers"] = Vector("centers", 1, center);
                arrays["slopes"] = Matrix("slopes", 3, 2, 0, 0, 0, 0, slope, 2);
                var bytes = Raw(manifest.ToJsonString(), [.. arrays.Values]);
                var before = AllocationCounter.Start();
                AssertWord("LimitExceeded", () => Load(file, bytes));
                Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1_000_000);
            }
        }
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    public void ChangedNumbersGiveNoOtherException(ulong seed)
    {
        // Change random bytes of the manifest or of the arrays, then add a correct checksum.
        var random = new Philox(seed);
        string[] names = ["pipeline", "alone", "shares"];
        var files = names.Select(name =>
            (Name: name, Bytes: File(name), Numbers: Parts(File(name)).Arrays.Values.Sum(array => array.Count))).ToArray();
        var loads = 0;
        for (var round = 0; round < 3000; round++)
        {
            var (name, original, numbers) = files[round % files.Length];
            var bytes = original.ToArray();
            var arrays = bytes.Length - 32 - (numbers * sizeof(double));
            var start = random.NextDouble() < 0.5 ? arrays : 8 + (int)BinaryPrimitives.ReadInt64LittleEndian(bytes);
            Change(bytes, start, 1 + (round % 3), random);
            IMulticlassClassificationModel loaded;
            try
            {
                loaded = Load(name, bytes);
            }
            catch (FormatException)
            {
                continue;
            }

            loads++;
            foreach (var query in new[] { Dense(1e200, -3), Dense(0, 0), Dense(1.7e308, -1.7e308) })
            {
                double[]? probabilities = null;
                var error = Record.Exception(() => { probabilities = [.. loaded.PredictProbabilities(query)]; });
                Assert.True(error is null or OverflowException, error?.ToString());
                Assert.True(probabilities is null || Math.Abs(probabilities.Sum() - 1) < 1e-6);
            }
        }

        // Most changes to the manifest make it invalid, and most changes to a number do not.
        Assert.InRange(loads, 500, 2500);
    }

    // A model alone and one in a pipeline.
    private static void CheckAll(ClassLabels classes, double penalty, Tensor<double> x, string[] y, Tensor<double> queries)
    {
        var classifier = Classifiers.MultinomialLogistic(classes, penalty);
        var alone = classifier.Fit(x, y, cancellationToken: Token);
        var bytes = Save(alone.Save);
        var loadedAlone = LoadAlone(bytes);
        Assert.Equal(bytes, Save(loadedAlone.Save));
        AssertSameModel(alone, loadedAlone);
        AssertSame(alone, loadedAlone, queries);

        var pipeline = Pipeline.Start(Transforms.Standardize()).Then(classifier).Fit(x, y, cancellationToken: Token);
        bytes = Save(pipeline.Save);
        var loaded = LoadPipeline<MultinomialLogisticClassificationModel>(bytes);
        Assert.Equal(bytes, Save(loaded.Save));
        AssertSameModel(pipeline.Model, loaded.Model);
        AssertSame(pipeline, loaded, queries);
    }

    private static void AssertSameModel(MultinomialLogisticClassificationModel expected,
        MultinomialLogisticClassificationModel actual)
    {
        AssertSameBits(expected.Intercepts.ToArray(), actual.Intercepts.ToArray());
        AssertSameBits(expected.State.Slopes, actual.State.Slopes);
        Assert.Equal((expected.FeatureCount, expected.Penalty, expected.Iterations, expected.ErrorBound),
            (actual.FeatureCount, actual.Penalty, actual.Iterations, actual.ErrorBound));
    }

    private static void AssertSame(IMulticlassClassificationModel expected, IMulticlassClassificationModel actual,
        Tensor<double> rows)
    {
        Assert.Equal(expected.Classes.Labels, actual.Classes.Labels, StringComparer.Ordinal);
        AssertSameBits([.. expected.PredictProbabilities(rows)], [.. actual.PredictProbabilities(rows)]);
        Assert.Equal(expected.PredictLabels(rows), actual.PredictLabels(rows));
    }

    private static void AssertSmallModel(MultinomialLogisticClassificationModel model)
    {
        Assert.Equal(s_classes, model.Classes);
        Assert.Equal((2, 3, 4, 1e-9), (model.FeatureCount, model.Penalty, model.Iterations, model.ErrorBound));
        Assert.Equal([1.75, 0.5, -2.25], model.Intercepts.ToArray());
        Assert.Equal([3, 2], model.Slopes.Lengths.ToArray());
        Assert.Equal((2, -1.5, 1), (model.Slopes[0, 1], model.Slopes[1, 0], model.Slopes[2, 0]));
    }

    private static MultinomialLogisticClassificationModel SmallModel() =>
        new(s_classes, [0.25, -1, 0.75], [1, -1], [0.5, 2, -1.5, 0, 1, -2], 3, 4, 1e-9);

    private static SavedArray[] SmallArrays() =>
    [
        Vector("centerScores", 0.25, -1, 0.75), Vector<double>("centers", 1, -1),
        Matrix("slopes", 3, 2, 0.5, 2, -1.5, 0, 1, -2),
    ];

    private static FittedStandardizer Scales() => new([10, 20], [2, 0.5], null, null);

    private static FittedMulticlassClassificationPipeline<MultinomialLogisticClassificationModel> SmallPipeline() =>
        new(Scales(), SmallModel());

    private static byte[] File(string name) => name switch
    {
        "pipeline" => Save(SmallPipeline().Save),
        "alone" => Save(SmallModel().Save),
        _ => Save(new FittedMulticlassClassificationPipeline<ClassShareClassificationModel>(Scales(),
            new ClassShareClassificationModel(2, s_classes, [0.5, 0.125, 0.375])).Save),
    };

    private static IMulticlassClassificationModel Load(string name, byte[] bytes) =>
        name == "alone" ? LoadAlone(bytes) : LoadPipeline<IMulticlassClassificationModel>(bytes);

    private static byte[] Save(Action<Stream, SavedFileLimits?> save)
    {
        using var stream = new MemoryStream();
        save(stream, null);
        return stream.ToArray();
    }

    private static FittedMulticlassClassificationPipeline<TModel> LoadPipeline<TModel>(byte[] bytes)
        where TModel : IMulticlassClassificationModel
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return Pipeline.LoadMulticlassClassifier<TModel>(stream);
    }

    private static MultinomialLogisticClassificationModel LoadAlone(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return MultinomialLogisticClassificationModel.Load(stream);
    }

    private static SavedArray Matrix(string name, int rows, int columns, params double[] values) =>
        SavedArray.Create<double>(name, values, rows, columns);

    // Two columns.
    private static Tensor<double> Dense(params double[] values) => Tensor.Create(values, [values.Length / 2, 2]);
}
