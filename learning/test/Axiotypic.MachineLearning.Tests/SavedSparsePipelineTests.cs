// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Numerics.Tensors;
using System.Text.Json;
using System.Text.Json.Nodes;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning;

public sealed class SavedSparsePipelineTests
{
    // Version 1 of the format, written out by hand. Every later version of the library must still read it.
    private const string Start =
        """{"format":"axiotypic.sparse-pipeline","version":1,"features":2,"elementType":"float64","steps":[""";

    private const string ScalerStep = """{"kind":"sparseScaler","scales":{"array":"scales"}},""";

    private const string RidgeStep =
        """{"kind":"sparseRidge","penalty":3,"intercept":2.5,"interceptExponent":0,"slopes":{"array":"slopes"}""" +
        ""","slopeExponent":0,"iterations":4,"errorBound":1E-09}]}""";

    private const string SmallRidgeStep =
        """{"kind":"sparseRidge","penalty":3,"intercept":1.5,"interceptExponent":-1074,"slopes":{"array":"slopes"}""" +
        ""","slopeExponent":-1076,"iterations":0,"errorBound":0}]}""";

    private static readonly JsonElement s_problems = ReferenceFile.Load("sparse_ridge.json").GetProperty("problems");

    private static readonly double s_tiny = Math.ScaleB(1, -1060);

    // Each has a penalty, features, targets and new rows.
    private static readonly Dictionary<string, (double Penalty, SparseMatrix<double> X, double[] Y, SparseMatrix<double> Queries)>
        s_examples = new()
        {
            ["ordinary"] = (0.1, Sparse(2, 0.1, 1.7, 0.4, 0, 1.9, 0.8, 0, 0.6, -1.3, 0.2), [0.3, 1.1, 2.4, -0.7, 0.9],
                Sparse(2, 0.5, 0.5, 0, 0, 1e-300, 0, -3, 1e10)),
            ["constant and empty columns"] = (2, Sparse(3, 1, 0, 7, 2, 0, 7, 4, 0, 7), [1, 2, 6], Sparse(3, 5, 5, 5, 0, 0, 0)),
            ["equal targets"] = (2, Sparse(2, 1, 0, 0, 3), [0.1, 0.1], Sparse(2, 5, 5)),

            // The coefficients need more digits than a subnormal double has.
            ["small targets"] = (1, Sparse(2, 1, 0, 0, 3, 2, 0), [3 * s_tiny, 5 * s_tiny, 11 * s_tiny],
                Sparse(2, 1, 1, 1e200, 0, 0, 0, 3, -7)),
            ["small slopes"] = (1e300, Sparse(2, 1e150, 0, 0, 3e150, 2e150, 0), [3e-165, 5e-165, 11e-165],
                Sparse(2, 1, 1, 1e150, -1e150, 1e300, 1e305)),

            // A product overflows, and the prediction does not.
            ["large rows"] = (1, Sparse(2, 1, 0, 0, 1, -1, 0, 0, -1), [30, -30, -30, 30],
                Sparse(2, 1e307, 1e307, 1.7e307, 1.6e307)),
        };

    public static TheoryData<string> Examples => [.. s_examples.Keys];

    public static TheoryData<string> Problems => ReferenceFile.Names(s_problems);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheStartOfAFileSaysWhatItHolds()
    {
        var bytes = Wrap("none", Start + ScalerStep + RidgeStep, [Vector("scales", 2, 0.5), Vector("slopes", 0.5, -1)]);
        using var stream = new MemoryStream(bytes);
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.sparse-pipeline", 1, SavedTrainingData.None, bytes.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
    }

    [Fact]
    public void APipelineFileHasTheDocumentedText()
    {
        var expected = Wrap("none", Start + ScalerStep + RidgeStep, [Vector("scales", 2, 0.5), Vector("slopes", 0.5, -1)]);
        var pipeline = new FittedSparsePipeline<SparseRidgeRegressionModel>(new([2, 0.5]), new(2.5, 0, [0.5, -1], 0, 3, 4, 1e-9));
        Assert.Equal(expected, Save(pipeline));
        Assert.Equal(SavedTrainingData.None, pipeline.TrainingData);
        AssertForeseesTrainingData(SavedTrainingData.None, pipeline.TryGetSavedTrainingData, pipeline.Save);

        var loaded = LoadPipeline<SparseRidgeRegressionModel>(expected);
        Assert.Equal([2, 0.5], loaded.Scaler.Scales);
        AssertRidge(loaded.Model, 2.5, [0.5, -1], 3, 4, 1e-9);
        Assert.Equal(SavedTrainingData.None, loaded.TrainingData);

        // 2.5 + 0.5 × 8 / 2 − 1 × 3 / 0.5
        Assert.Equal([-1.5, 2.5], loaded.Predict(Sparse(2, 8, 3, 0, 0)));
        Assert.Throws<ArgumentException>("features", () => loaded.Predict(Sparse(3, 1, 2, 3)));
    }

    [Fact]
    public void AFileOfAModelAloneHasTheDocumentedText()
    {
        var expected = Wrap("none", Start + RidgeStep, [Vector("slopes", 0.5, -1)]);
        var model = new SparseRidgeRegressionModel(2.5, 0, [0.5, -1], 0, 3, 4, 1e-9);
        Assert.Equal(expected, Save(model));
        Assert.Equal(SavedTrainingData.None, model.TrainingData);

        var loaded = LoadModel(expected);
        AssertRidge(loaded, 2.5, [0.5, -1], 3, 4, 1e-9);
        Assert.Equal(SavedTrainingData.None, loaded.TrainingData);
        Assert.Equal([3.5], loaded.Predict(Sparse(2, 8, 3)));
    }

    [Fact]
    public void AFileKeepsTheDigitsThatTheCoefficientsLose()
    {
        // In units of the smallest double, the intercept is 1.5 and the slopes are 0.75 and 4. The intercept and the
        // first slope round to 2 and 1.
        const double unit = double.Epsilon;
        var expected = Wrap("none", Start + SmallRidgeStep, [Vector<double>("slopes", 3, 16)]);
        Assert.Equal(expected, Save(new SparseRidgeRegressionModel(1.5, -1074, [3, 16], -1076, 3, 0, 0)));

        var loaded = LoadModel(expected);
        AssertRidge(loaded, 2 * unit, [unit, 4 * unit], 3, 0, 0);

        // 1.5 + 0.75 × 10 is 9, and the rounded coefficients would give 12.
        Assert.Equal([9 * unit, 13 * unit], loaded.Predict(Sparse(2, 10, 0, 10, 1)));
        Assert.Equal(expected, Save(loaded));
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void ALoadedModelPredictsTheSameBits(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var (penalty, x, y, queries) = s_examples[name];
        CheckBoth(Regressors.SparseRidge(penalty), x, y, queries);
    }

    [Theory]
    [MemberData(nameof(Problems))]
    public void AReferenceProblemPredictsTheSameBits(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = ReferenceFile.Find(s_problems, name);
        var targets = ReferenceFile.Doubles(problem.GetProperty("targets"));
        var features = SparseMatrix.FromCompressedRows<double>(targets.Length, problem.GetProperty("columns").GetInt32(),
            Integers("offsets"), Integers("indices"), ReferenceFile.Doubles(problem.GetProperty("values")));
        CheckBoth(Regressors.SparseRidge(problem.GetProperty("penalty").GetDouble()), features, targets, features);

        int[] Integers(string property) =>
            [.. problem.GetProperty(property).EnumerateArray().Select(value => value.GetInt32())];
    }

    [Fact]
    public void TheExamplesReachEveryWayToPredict()
    {
        // The names say which examples have coefficients that a double cannot hold, and which have a product that
        // overflows. If a change to the solver made that untrue, the tests above would check less than they seem to.
        foreach (var (name, (penalty, x, y, queries)) in s_examples)
        {
            var model = Regressors.SparseRidge(penalty).Fit(x, y, cancellationToken: Token);
            Assert.Equal(name.StartsWith("small", StringComparison.Ordinal), model.State.SlopeExponent != 0);
            Assert.Equal(name.StartsWith("small", StringComparison.Ordinal), model.State.InterceptExponent != 0);
            var overflows = queries.Values.ToArray().Zip(queries.ColumnIndices.ToArray(), (value, column) => value * model.Slopes[column])
                .Any(double.IsInfinity);
            Assert.Equal(name == "large rows", overflows);
        }
    }

    [Fact]
    public void ManyColumnsStayInOrder()
    {
        // More columns than the limit for a design, which does not apply here.
        const int columns = 150_000;
        Assert.True(columns > SavedFileLimits.Default.MaxColumns);
        var random = new Pcg64Dxsm(3);
        double[] slopes = [.. Enumerable.Range(0, columns).Select(_ => random.NextDouble() - 0.5)];
        double[] scales = [.. Enumerable.Range(0, columns).Select(_ => random.NextDouble() + 0.5)];
        var pipeline = new FittedSparsePipeline<SparseRidgeRegressionModel>(new(scales), new(1, 0, slopes, 0, 1, 1, 0));
        var loaded = LoadPipeline<SparseRidgeRegressionModel>(Save(pipeline));
        AssertSameBits(slopes, loaded.Model.Slopes.ToArray());
        AssertSameBits(scales, loaded.Scaler.Scales.ToArray());
    }

    [Fact]
    public void SavingCopiesNoArrayAndLoadingKeepsOnlyOne()
    {
        const int columns = 100_000;
        const long array = columns * sizeof(double);
        double[] ones = [.. Enumerable.Repeat(1.0, columns)];
        var pipeline = new FittedSparsePipeline<SparseRidgeRegressionModel>(new(ones), new(1, 0, ones, 0, 1, 1, 0));
        Assert.InRange(AllocationCounter.Allocated(() => Saved(SavedFileLimits.Default)), 0, array / 4);
        Assert.InRange(AllocationCounter.Allocated(() => Assert.Throws<NotSupportedException>(
            () => Saved(new() { MaxFileBytes = 1 }))), 0, array / 4);

        // The reader makes one array from the bytes, and the format copies it into the model.
        var bytes = Save(pipeline.Model);
        Assert.InRange(AllocationCounter.Allocated(() => LoadModel(bytes)), 2 * array, (2 * array) + (array / 4));

        object Saved(SavedFileLimits limits)
        {
            pipeline.Save(Stream.Null, limits);
            return pipeline;
        }
    }

    [Fact]
    public void LoadChecksWhatTheFileHolds()
    {
        var pipeline = SmallPipeline();
        var bytes = Save(pipeline);
        var query = Sparse(2, 3, 4);
        var loaded = LoadPipeline<ISparseRegressionModel>(bytes);
        Assert.IsType<SparseRidgeRegressionModel>(loaded.Model);
        AssertSameBits(pipeline.Predict(query), loaded.Predict(query));
        AssertWord("UnsupportedContent", () => LoadPipeline<OwnModel>(bytes));

        // Each of the two kinds of file names the method that reads the other.
        AssertNames("SparsePipeline.Load", () => LoadModel(bytes));
        AssertNames("SparseRidgeRegressionModel.Load", () => LoadPipeline<ISparseRegressionModel>(Save(pipeline.Model)));

        // A dense pipeline has another format. A ridge or least squares file also has arrays of integers.
        AssertWord("UnknownFormat", () => Pipeline.Load<IRegressionModel>(new MemoryStream(bytes)));
        AssertOtherFormat(Regressors.Mean());
        AssertOtherFormat(Regressors.Ridge(1));
        AssertOtherFormat(Regressors.OrdinaryLeastSquares());

        static void AssertOtherFormat<TModel>(IRegressor<TModel> regressor) where TModel : IRegressionModel
        {
            using var dense = new MemoryStream();
            Pipeline.Start(Transforms.Standardize()).Then(regressor)
                .Fit(Tensor.Create<double>([1, 2, 4], [3, 1]), [1, 2, 6], cancellationToken: Token).Save(dense);
            AssertWord("UnknownFormat", () => LoadPipeline<ISparseRegressionModel>(dense.ToArray()));
            AssertWord("UnknownFormat", () => LoadModel(dense.ToArray()));
        }

        static void AssertNames(string method, Action action)
        {
            var error = Assert.Throws<FormatException>(action);
            Assert.StartsWith("UnsupportedContent. ", error.Message, StringComparison.Ordinal);
            Assert.Contains(method, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnUnknownModelFailsBeforeTheFirstByte()
    {
        var x = Sparse(1, 1, 2, 0);
        double[] y = [1, 2, 3];
        var start = SparsePipeline.Start(Transforms.ScaleSparse());
        var own = start.Then(new OwnRegressor()).Fit(x, y, cancellationToken: Token);
        AssertNotSaved("UnknownStep. The model 'OwnModel'", own);
        Assert.Throws<NotSupportedException>(() => own.TrainingData);
        AssertHasNoSavedForm(own.TryGetSavedTrainingData);

        var nested = start.Then(start.Then(Regressors.SparseRidge(1))).Fit(x, y, cancellationToken: Token);
        AssertNotSaved("UnknownStep. ", nested);
        AssertHasNoSavedForm(nested.TryGetSavedTrainingData);

        var wrongWidth = new FittedSparsePipeline<SparseRidgeRegressionModel>(own.Scaler, SmallPipeline().Model);
        AssertNotSaved("DimensionMismatch. ", wrongWidth);

        static void AssertNotSaved<T>(string start, FittedSparsePipeline<T> pipeline) where T : ISparseRegressionModel
        {
            using var stream = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => pipeline.Save(stream));
            Assert.StartsWith(start, error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }
    }

    [Fact]
    public void SaveAndLoadApplyTheLimitsAndLeaveTheStreamOpen()
    {
        var pipeline = SmallPipeline();
        var model = pipeline.Model;
        Check(Save(pipeline), pipeline.Save, (stream, limits) => SparsePipeline.Load<ISparseRegressionModel>(stream, limits));
        Check(Save(model), model.Save, (stream, limits) => SparseRidgeRegressionModel.Load(stream, limits));

        static void Check(byte[] bytes, Action<Stream, SavedFileLimits?> save, Action<Stream, SavedFileLimits?> load)
        {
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
        var bytes = Save(SmallPipeline());
        for (var length = 0; length < bytes.Length; length++)
        {
            AssertWord("Truncated", () => LoadPipeline<ISparseRegressionModel>(bytes[..length]));
        }

        AssertWord("TrailingData", () => LoadPipeline<ISparseRegressionModel>([.. bytes, 0]));
        for (var i = 0; i < bytes.Length; i++)
        {
            var changed = bytes.ToArray();
            changed[i] ^= 1;
            Assert.Throws<FormatException>(() => LoadPipeline<ISparseRegressionModel>(changed));
        }
    }

    public static TheoryData<string, string, string, string> ManifestChanges => new()
    {
        { "UnknownFormat", "", "format", "\"axiotypic.pipeline\"" },
        { "UnknownVersion", "", "version", "2" },
        { "UnknownField", "", "extra", "1" },
        { "MissingField", "", "elementType", "" },
        { "UnknownType", "", "elementType", "\"float32\"" },
        { "InvalidValue", "", "features", "0" },
        { "DimensionMismatch", "", "features", "3" },
        { "DimensionMismatch", "", "features", "2147483647" },
        { "InvalidReference", "", "steps", "[]" },
        { "UnknownStep", "steps/1", "kind", "\"ridge\"" },
        { "UnknownStep", "steps/0", "kind", "\"standardizer\"" },
        { "UnsupportedContent", "steps/1", "kind", "\"sparseScaler\"" },
        { "UnsupportedContent", "steps/0", "kind", "\"sparseRidge\"" },
        { "UnknownField", "steps/0", "extra", "1" },
        { "InvalidReference", "steps/0", "scales", "" },
        { "InvalidReference", "steps/0", "scales", "{\"array\":\"other\"}" },
        { "UnknownField", "steps/1", "extra", "1" },
        { "InvalidValue", "steps/1", "penalty", "0" },
        { "InvalidValue", "steps/1", "penalty", "1e999" },
        { "InvalidValue", "steps/1", "intercept", "\"NaN\"" },
        { "MissingField", "steps/1", "intercept", "" },
        { "MissingField", "steps/1", "interceptExponent", "" },
        { "MissingField", "steps/1", "slopeExponent", "" },
        { "InvalidValue", "steps/1", "slopeExponent", "0.5" },
        { "LimitExceeded", "steps/1", "interceptExponent", "2049" },
        { "LimitExceeded", "steps/1", "slopeExponent", "-2049" },
        { "LimitExceeded", "steps/1", "interceptExponent", "2048" },
        { "LimitExceeded", "steps/1", "slopeExponent", "2048" },
        { "InvalidValue", "steps/1", "iterations", "-1" },
        { "InvalidValue", "steps/1", "iterations", "1.5" },
        { "InvalidValue", "steps/1", "errorBound", "-1e-9" },
        { "MissingField", "steps/1", "errorBound", "" },
    };

    [Theory]
    [MemberData(nameof(ManifestChanges))]
    public void AChangedManifestFailsWithItsWord(string word, string path, string field, string json)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(json);
        var (manifest, arrays) = Parts(Save(SmallPipeline()));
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

        AssertWord(word, () => LoadPipeline<ISparseRegressionModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));
    }

    [Theory]
    [InlineData("interceptExponent", 2049)]
    [InlineData("interceptExponent", int.MinValue)]
    [InlineData("slopeExponent", int.MaxValue)]
    [InlineData("slopeExponent", -2049)]
    public void AnExponentOutOfRangeFailsEvenForZeros(string field, int exponent)
    {
        // Zero times any power of two is zero, so no coefficient overflows.
        var (manifest, arrays) = Parts(Save(new SparseRidgeRegressionModel(0, 0, [0, 0], 0, 1, 0, 0)));
        var step = manifest["content"]!["steps"]![0]!;
        step[field] = Math.Sign(exponent) * 2048;
        _ = LoadModel(Raw(manifest.ToJsonString(), [.. arrays.Values]));
        step[field] = exponent;
        AssertWord("LimitExceeded", () => LoadModel(Raw(manifest.ToJsonString(), [.. arrays.Values])));
    }

    [Theory]
    [InlineData("""[]""")]
    [InlineData("""[{"kind":"sparseScaler"}]""")]
    [InlineData("""[{"kind":"sparseRidge"},{"kind":"sparseScaler"}]""")]
    [InlineData("""[{"kind":"sparseScaler"},{"kind":"sparseScaler"},{"kind":"sparseRidge"}]""")]
    public void OtherOrdersOfTheStepsFail(string steps)
    {
        var bytes = Wrap("none", Start[..^1] + steps + "}", []);
        AssertWord("UnsupportedContent", () => LoadPipeline<ISparseRegressionModel>(bytes));
        AssertWord("UnsupportedContent", () => LoadModel(bytes));
    }

    [Theory]
    [InlineData("derived")]
    [InlineData("rows")]
    public void TheTrainingDataValueMustMatchTheContent(string value)
    {
        var (manifest, arrays) = Parts(Save(SmallPipeline()));
        manifest["trainingData"] = value;
        AssertWord("InvalidValue", () => LoadPipeline<ISparseRegressionModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));
    }

    [Fact]
    public void AnArrayWithBadValuesFailsWithItsWord()
    {
        foreach (var scale in new[] { 0, -1, double.NaN, double.PositiveInfinity, Math.BitDecrement(Math.ScaleB(1, -1022)) })
        {
            Check("InvalidValue", "scales", scale, 1);
        }

        Check("InvalidValue", "slopes", 1, double.NaN);
        Check("InvalidValue", "slopes", double.NegativeInfinity, 1);
        Check<double>("DimensionMismatch", "slopes", 1);
        Check<double>("DimensionMismatch", "scales", 1, 1, 1);
        Check<int>("UnknownType", "slopes", 1, 2);
        _ = LoadPipeline<ISparseRegressionModel>(File("scales", Math.ScaleB(1, -1022), double.MaxValue));

        static void Check<T>(string word, string name, params T[] values) where T : unmanaged =>
            AssertWord(word, () => LoadPipeline<ISparseRegressionModel>(File(name, values)));

        static byte[] File<T>(string name, params T[] values) where T : unmanaged
        {
            var (manifest, arrays) = Parts(Save(SmallPipeline()));
            arrays[name] = Vector(name, values);
            return Raw(manifest.ToJsonString(), [.. arrays.Values]);
        }
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    public void ChangedNumbersGiveNoOtherException(ulong seed)
    {
        // Change random bytes of the manifest or of the arrays, then add a correct checksum.
        var random = new Philox(seed);
        var files = s_examples.Values.Select(example => Save(Plan(Regressors.SparseRidge(example.Penalty))
            .Fit(example.X, example.Y, cancellationToken: Token))).ToArray();
        var loads = 0;
        for (var round = 0; round < 3000; round++)
        {
            var bytes = files[round % files.Length].ToArray();
            var width = s_examples.Values.ElementAt(round % files.Length).X.ColumnCount;
            var arrays = bytes.Length - 32 - (2 * width * sizeof(double));
            var start = random.NextDouble() < 0.5 ? arrays : 8 + (int)BinaryPrimitives.ReadInt64LittleEndian(bytes);
            Change(bytes, start, 1 + (round % 3), random);
            FittedSparsePipeline<ISparseRegressionModel> loaded;
            try
            {
                loaded = LoadPipeline<ISparseRegressionModel>(bytes);
            }
            catch (FormatException)
            {
                continue;
            }

            loads++;
            var query = Sparse(loaded.FeatureCount, [.. Enumerable.Range(0, loaded.FeatureCount).Select(j => j % 2 == 0 ? 1e200 : -3)]);
            var error = Record.Exception(() => loaded.Predict(query));
            Assert.True(error is null or OverflowException, error?.ToString());
        }

        // Most changes to the manifest make it invalid, and most changes to a number do not.
        Assert.InRange(loads, 500, 2500);
    }

    private static void CheckBoth(SparseRidgeRegressor regressor, SparseMatrix<double> x, double[] y, SparseMatrix<double> queries)
    {
        var model = regressor.Fit(x, y, cancellationToken: Token);
        var bytes = Save(model);
        var loadedModel = LoadModel(bytes);
        Assert.Equal(bytes, Save(loadedModel));
        AssertSameModel(model, loadedModel);
        AssertSameBits(model.Predict(queries), loadedModel.Predict(queries));

        var pipeline = Plan(regressor).Fit(x, y, cancellationToken: Token);
        bytes = Save(pipeline);
        var loaded = LoadPipeline<SparseRidgeRegressionModel>(bytes);
        Assert.Equal(bytes, Save(loaded));
        AssertSameBits(pipeline.Scaler.Scales.ToArray(), loaded.Scaler.Scales.ToArray());
        AssertSameModel(pipeline.Model, loaded.Model);
        AssertSameBits(pipeline.Predict(queries), loaded.Predict(queries));
    }

    private static void AssertSameModel(SparseRidgeRegressionModel expected, SparseRidgeRegressionModel actual)
    {
        AssertRidge(actual, expected.Intercept, expected.Slopes.ToArray(), expected.Penalty, expected.Iterations, expected.ErrorBound);
        Assert.Equal((expected.State.InterceptExponent, expected.State.SlopeExponent),
            (actual.State.InterceptExponent, actual.State.SlopeExponent));
    }

    private static void AssertRidge(SparseRidgeRegressionModel model, double intercept, double[] slopes, double penalty,
        int iterations, double errorBound)
    {
        AssertSameBits([intercept, .. slopes], [model.Intercept, .. model.Slopes]);
        Assert.Equal((slopes.Length, penalty, iterations, errorBound),
            (model.FeatureCount, model.Penalty, model.Iterations, model.ErrorBound));
    }

    private static SparseRegressionPipeline<SparseRidgeRegressionModel> Plan(SparseRidgeRegressor regressor) =>
        SparsePipeline.Start(Transforms.ScaleSparse()).Then(regressor);

    private static FittedSparsePipeline<SparseRidgeRegressionModel> SmallPipeline() =>
        Plan(Regressors.SparseRidge(3)).Fit(Sparse(2, -1, 0, 0, 2, 1, 0), [1, 4, 4], cancellationToken: Token);

    private static SparseMatrix<double> Sparse(int columns, params double[] dense) =>
        SparseMatrix.FromDense(new ReadOnlyTensorSpan<double>(dense, [dense.Length / columns, columns]));

    private static byte[] Save<TModel>(FittedSparsePipeline<TModel> pipeline) where TModel : ISparseRegressionModel
    {
        using var stream = new MemoryStream();
        pipeline.Save(stream);
        return stream.ToArray();
    }

    private static byte[] Save(SparseRidgeRegressionModel model)
    {
        using var stream = new MemoryStream();
        model.Save(stream);
        return stream.ToArray();
    }

    private static FittedSparsePipeline<TModel> LoadPipeline<TModel>(byte[] bytes) where TModel : ISparseRegressionModel
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return SparsePipeline.Load<TModel>(stream);
    }

    private static SparseRidgeRegressionModel LoadModel(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return SparseRidgeRegressionModel.Load(stream);
    }

    private sealed class OwnRegressor : ISparseRegressor<OwnModel>
    {
        public OwnModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => new(features.ColumnCount);
    }

    private sealed class OwnModel(int featureCount) : ISparseRegressionModel
    {
        public int FeatureCount => featureCount;

        public double[] Predict(SparseMatrix<double> features) => new double[features.RowCount];

        public void PredictInto(SparseMatrix<double> features, Span<double> destination) => destination.Clear();
    }
}
