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

public sealed class SavedClassifierTests
{
    // Version 1 of the format, written out by hand. Every later version of the library must still read it.
    private const string Start =
        """{"format":"axiotypic.binary-classifier","version":1,"features":2,"elementType":"float64","labelRule":""" +
        """{"positiveLabel":7,"negativeLabel":-1.5,"threshold":0.25,"tieIsPositive":false},"steps":[""";

    private const string StandardizerStep =
        """{"kind":"standardizer","means":{"array":"means"},"scales":{"array":"scales"}},""";

    private const string ScalerStep = """{"kind":"sparseScaler","scales":{"array":"scales"}},""";

    private const string LogisticStep =
        """{"kind":"logistic","penalty":3,"centerLogOdds":0.5,"centers":{"array":"centers"},"slopes":{"array":"slopes"}""" +
        ""","iterations":4,"errorBound":1E-09}]}""";

    private const string ShareStep = """{"kind":"positiveShare","positiveShare":0.75,"logOdds":1.0986122886681098}]}""";

    private static readonly LabelRule s_rule = new(positiveLabel: 7, negativeLabel: -1.5, threshold: 0.25, tieIsPositive: false);

    private static readonly JsonElement s_problems = ReferenceFile.Load("logistic.json").GetProperty("problems");

    // Each has a classifier, two columns of features, targets and new rows.
    private static readonly Dictionary<string, (LogisticClassifier Classifier, double[] X, double[] Y, double[] Queries)> s_examples =
        new()
        {
            ["ordinary"] = (Classifiers.Logistic(0.1), [0.1, 1.7, 0.4, 0, 1.9, 0.8, 0, 0.6, -1.3, 0.2], [0, 1, 1, 0, 1],
                [0.5, 0.5, 0, 0, 1e-300, 0, -3, 1e10]),

            // The label is negative zero, and the intercept is far larger than any log odds.
            ["years"] = (Classifiers.Logistic(0.01, new LabelRule(-0.0, 3.5, 1.0 / 3, tieIsPositive: false)),
                [2001, 0.1, 2002, 0, 2003, 0.4, 2004, 0, 2005, 0.3], [3.5, 3.5, -0.0, 3.5, -0.0], [2003.5, 0.2, 2030, 0, 0, 0]),
            ["constant and empty columns"] = (Classifiers.Logistic(2), [0.1, 0, 0.1, 0, 0.1, 0], [0, 1, 1], [0.1, 0, 5, 5]),

            // Each product overflows, and their sum does not.
            ["large rows"] = (Classifiers.Logistic(0.001), [2, 0, 0, 2, -2, 0, 0, -2], [1, 0, 0, 1],
                [1.7e308, 1.69e308, -1.7e308, -1.69e308, 1.7e308, -1.7e308]),
        };

    public static TheoryData<string> Examples => [.. s_examples.Keys];

    public static TheoryData<string> Problems => ReferenceFile.Names(s_problems);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("dense")]
    [InlineData("sparse")]
    [InlineData("alone")]
    [InlineData("share")]
    public void TheStartOfAFileSaysWhatItHolds(string name)
    {
        var bytes = File(name);
        using var stream = new MemoryStream(bytes);
        var info = SavedFileInfo.Read(stream);
        Assert.Equal(("axiotypic.binary-classifier", 1, SavedTrainingData.None, bytes.Length),
            (info.Format, info.Version, info.TrainingData, info.Length));
    }

    [Fact]
    public void ADensePipelineHasTheDocumentedText()
    {
        var expected = Wrap("none", Start + StandardizerStep + LogisticStep,
            [Vector<double>("means", 10, 20), Vector("scales", 2, 0.5), Vector<double>("centers", 1, -1), Vector("slopes", 0.5, 2)]);
        var pipeline = DensePipeline();
        Assert.Equal(expected, Save(pipeline.Save));
        Assert.Equal(SavedTrainingData.None, pipeline.TrainingData);
        AssertForeseesTrainingData(SavedTrainingData.None, pipeline.TryGetSavedTrainingData, pipeline.Save);

        var loaded = LoadDense<LogisticClassificationModel>(expected);
        Assert.Equal([10, 20], loaded.Standardizer.Means.ToArray());
        Assert.Equal([2, 0.5], loaded.Standardizer.Scales.ToArray());
        Assert.Equal((s_rule, SavedTrainingData.None), (loaded.LabelRule, loaded.TrainingData));
        AssertSmallModel(loaded.Model);

        // The standardized rows are (2, 1) and (1, −1), so the log odds are 0.5 + 1 × 0.5 + 2 × 2 and 0.5.
        Assert.Equal([5, 0.5], loaded.PredictLogOdds(Dense(14, 20.5, 12, 19.5)));
        Assert.Throws<ArgumentException>("features", () => loaded.PredictLogOdds(Tensor.Create<double>([1, 2, 3], [1, 3])));
    }

    [Fact]
    public void ASparsePipelineHasTheDocumentedText()
    {
        var expected = Wrap("none", Start + ScalerStep + LogisticStep,
            [Vector("scales", 2, 0.5), Vector<double>("centers", 1, -1), Vector("slopes", 0.5, 2)]);
        var pipeline = SparsePipelineOf(SmallModel());
        Assert.Equal(expected, Save(pipeline.Save));
        Assert.Equal(SavedTrainingData.None, pipeline.TrainingData);
        AssertForeseesTrainingData(SavedTrainingData.None, pipeline.TryGetSavedTrainingData, pipeline.Save);

        var loaded = LoadSparse<LogisticClassificationModel>(expected);
        Assert.Equal([2, 0.5], loaded.Scaler.Scales);
        Assert.Equal((s_rule, SavedTrainingData.None), (loaded.LabelRule, loaded.TrainingData));
        AssertSmallModel(loaded.Model);

        // The scaled rows are (2, 1) and (0, 0), and the intercept is 0.5 − 1 × 0.5 + 1 × 2.
        Assert.Equal([5, 2], loaded.PredictLogOdds(Sparse(4, 0.5, 0, 0)));
        Assert.Throws<ArgumentException>("features", () => loaded.PredictLogOdds(Sparse(Tensor.Create<double>([1, 2, 3], [1, 3]))));
    }

    [Fact]
    public void AFileOfAModelAloneHasTheDocumentedText()
    {
        var expected = Wrap("none", Start + LogisticStep, [Vector<double>("centers", 1, -1), Vector("slopes", 0.5, 2)]);
        var model = SmallModel();
        Assert.Equal(expected, Save(model.Save));
        Assert.Equal(SavedTrainingData.None, model.TrainingData);

        var loaded = LoadAlone(expected);
        AssertSmallModel(loaded);
        Assert.Equal(SavedTrainingData.None, loaded.TrainingData);
        Assert.Equal([5, 0.5], loaded.PredictLogOdds(Dense(2, 1, 1, -1)));
        Assert.Equal([5, 0.5], loaded.PredictLogOdds(Sparse(2, 1, 1, -1)));
    }

    [Fact]
    public void ABaselineInAPipelineHasTheDocumentedText()
    {
        // Three positive rows in four, whose odds are three.
        var fitted = Classifiers.PositiveShare(s_rule).Fit(Dense(1, 2, 3, 4, 5, 6, 7, 8), [7, 7, -1.5, 7], cancellationToken: Token);
        Assert.Equal((0.75, Math.Log(3)), (fitted.PositiveShare, fitted.LogOdds));
        var model = new PositiveShareClassificationModel(2, s_rule, 0.75, 1.0986122886681098);
        var dense = new FittedClassificationPipeline<PositiveShareClassificationModel>(new([10, 20], [2, 0.5], null, null), model);
        var expected = Wrap("none", Start + StandardizerStep + ShareStep,
            [Vector<double>("means", 10, 20), Vector("scales", 2, 0.5)]);
        Assert.Equal(expected, Save(dense.Save));
        Assert.Equal(SavedTrainingData.None, dense.TrainingData);
        AssertForeseesTrainingData(SavedTrainingData.None, dense.TryGetSavedTrainingData, dense.Save);
        var loaded = LoadDense<PositiveShareClassificationModel>(expected);
        Assert.Equal(0.75, loaded.Model.PositiveShare);
        AssertSameDense(dense, loaded, Dense(1, 2, 3, 4));
        Assert.Equal([1.0986122886681098], loaded.PredictLogOdds(Dense(1, 2)));
        Assert.Equal([7], loaded.PredictLabels(Dense(1, 2)));

        expected = Wrap("none", Start + ScalerStep + ShareStep, [Vector("scales", 2, 0.5)]);
        var sparse = SparsePipelineOf(model);
        Assert.Equal(expected, Save(sparse.Save));
        AssertSameSparse(sparse, LoadSparse<PositiveShareClassificationModel>(expected), Sparse(1, 2, 3, 4));
    }

    [Fact]
    public void AWeightedShareSurvivesRoundingAtTheSmallestProbability()
    {
        var plan = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.PositiveShare());
        // The two ratios straddle half the smallest double. Their log odds round to the same number.
        foreach (var (negative, expected) in new[] { (6.0, 0.0), (Math.BitDecrement(6), double.Epsilon) })
        {
            var fitted = plan.FitWeighted(Dense(1, 2, 1, 2), [1, 0], [3 * double.Epsilon, negative], cancellationToken: Token);
            Assert.Equal(expected, fitted.Model.PositiveShare);
            var loaded = LoadDense<PositiveShareClassificationModel>(Save(fitted.Save));
            AssertSameDense(fitted, loaded, Dense(1, 2));
        }
    }

    [Fact]
    public void TheLogOddsOfABaselineAreReadAndNotCalculated()
    {
        // The last bit of a logarithm can differ between systems, so the file decides.
        var saved = Math.BitIncrement(1.0986122886681098);
        var model = LoadDense<PositiveShareClassificationModel>(Save(Baseline(0.75, saved).Save));
        AssertSameBits([saved], model.PredictLogOdds(Dense(1, 2)));

        // With very unequal weights a share can round to 0 or 1. Its finite log odds still survive the round trip.
        foreach (var (share, logOdds) in new[] { (0.0, -800.0), (1, 800) })
        {
            var loaded = LoadDense<PositiveShareClassificationModel>(Save(Baseline(share, logOdds).Save));
            AssertSameBits([share], loaded.PredictProbabilities(Dense(1, 2)));
            AssertSameBits([logOdds], loaded.PredictLogOdds(Dense(1, 2)));
            AssertWord("InvalidValue", () => LoadDense<PositiveShareClassificationModel>(Save(Baseline(share, -logOdds).Save)));
        }

        // A full unit at the bottom of the range is too large a discrepancy to be rounding.
        AssertWord("InvalidValue", () => LoadDense<PositiveShareClassificationModel>(Save(Baseline(double.Epsilon, -800).Save)));
        AssertWord("InvalidValue", () => LoadDense<PositiveShareClassificationModel>(Save(Baseline(0, Math.Log(double.Epsilon)).Save)));

        static FittedClassificationPipeline<PositiveShareClassificationModel> Baseline(double share, double logOdds) =>
            new(new([10, 20], [2, 0.5], null, null), new(2, s_rule, share, logOdds));
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void ALoadedModelPredictsTheSameBits(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var (classifier, x, y, queries) = s_examples[name];
        CheckAll(classifier, Dense(x), y, Dense(queries));
    }

    [Theory]
    [MemberData(nameof(Problems))]
    public void AReferenceProblemPredictsTheSameBits(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var problem = ReferenceFile.Find(s_problems, name);
        var targets = ReferenceFile.Doubles(problem.GetProperty("targets"));
        var features = Tensor.Create(ReferenceFile.Doubles(problem.GetProperty("features")),
            [targets.Length, problem.GetProperty("columns").GetInt32()]);
        CheckAll(Classifiers.Logistic(problem.GetProperty("penalty").GetDouble()), features, targets, features);
    }

    [Fact]
    public void TheExamplesReachEveryWayToPredict()
    {
        // The names say which example has a product that overflows, and which has a center that costs the intercept digits.
        // If a change to the solver made that untrue, the tests above would check less than they seem to.
        foreach (var (name, (classifier, x, y, queries)) in s_examples)
        {
            var model = classifier.Fit(Dense(x), y, cancellationToken: Token);
            Assert.Equal(name == "large rows", queries.Where((value, i) => double.IsInfinity(value * model.Slopes[i % 2])).Any());
            Assert.All(model.PredictLogOdds(Dense(queries)), value => Assert.False(double.IsNaN(value)));
            Assert.Equal(name == "years", Math.Abs(model.Intercept) > 1000);
            Assert.Equal(name.StartsWith("constant", StringComparison.Ordinal), model.Slopes[0] == 0);
        }
    }

    [Fact]
    public void ALoadedModelKeepsTheRuleForATie()
    {
        foreach (var tieIsPositive in new[] { true, false })
        {
            var rule = new LabelRule(threshold: 0.25, tieIsPositive: tieIsPositive);
            var baseline = Pipeline.Start(Transforms.Standardize()).Then(Classifiers.PositiveShare(rule))
                .Fit(Dense(1, 2, 3, 4, 5, 6, 7, 8), [0, 0, 1, 0], cancellationToken: Token);
            var loaded = LoadDense<IBinaryClassificationModel>(Save(baseline.Save));
            Assert.Equal(rule, loaded.LabelRule);
            Assert.Equal([0.25], loaded.PredictProbabilities(Dense(1, 2)));
            Assert.Equal([tieIsPositive ? 1 : 0], loaded.PredictLabels(Dense(1, 2)));
        }
    }

    [Fact]
    public void ManyColumnsStayInOrderAndAreCopiedOnce()
    {
        // More columns than the limit for a design, which does not apply here.
        const int columns = 150_000;
        const long array = columns * sizeof(double);
        Assert.True(columns > SavedFileLimits.Default.MaxColumns);
        var random = new Pcg64Dxsm(3);
        double[] slopes = Numbers(-0.5), centers = Numbers(0), scales = Numbers(0.5);
        var pipeline = new FittedSparseClassificationPipeline<LogisticClassificationModel>(new(scales),
            new(0.5, centers, slopes, s_rule, 3, 4, 1e-9));
        var bytes = Save(pipeline.Save);
        var loaded = LoadSparse<LogisticClassificationModel>(bytes);
        AssertSameBits(slopes, loaded.Model.Slopes.ToArray());
        AssertSameBits(centers, loaded.Model.State.Centers);
        AssertSameBits(scales, loaded.Scaler.Scales.ToArray());

        Assert.InRange(AllocationCounter.Allocated(() => SaveNowhere(SavedFileLimits.Default)), 0, array / 4);
        Assert.InRange(AllocationCounter.Allocated(() => Assert.Throws<NotSupportedException>(
            () => SaveNowhere(new() { MaxFileBytes = 1 }))), 0, array / 4);

        double[] Numbers(double start) => [.. Enumerable.Range(0, columns).Select(_ => random.NextDouble() + start)];

        object SaveNowhere(SavedFileLimits limits)
        {
            pipeline.Save(Stream.Null, limits);
            return pipeline;
        }
    }

    [Fact]
    public void LoadChecksWhatTheFileHolds()
    {
        byte[] dense = Save(DensePipeline().Save), sparse = Save(SparsePipelineOf(SmallModel()).Save), alone = Save(SmallModel().Save);
        Assert.IsType<LogisticClassificationModel>(LoadDense<IBinaryClassificationModel>(dense).Model);
        Assert.IsType<LogisticClassificationModel>(LoadSparse<ISparseBinaryClassificationModel>(sparse).Model);
        AssertWord("UnsupportedContent", () => LoadDense<PositiveShareClassificationModel>(dense));
        AssertWord("UnsupportedContent", () => LoadSparse<PositiveShareClassificationModel>(sparse));

        // Each kind of file names the method that reads it.
        foreach (var load in new Action<byte[]>[] { bytes => LoadSparse<ISparseBinaryClassificationModel>(bytes), bytes => LoadAlone(bytes) })
        {
            AssertNames(" Pipeline.LoadClassifier.", () => load(dense));
        }

        foreach (var load in new Action<byte[]>[] { bytes => LoadDense<IBinaryClassificationModel>(bytes), bytes => LoadAlone(bytes) })
        {
            AssertNames(" SparsePipeline.LoadClassifier.", () => load(sparse));
        }

        AssertNames(" LogisticClassificationModel.Load.", () => LoadDense<IBinaryClassificationModel>(alone));
        AssertNames(" LogisticClassificationModel.Load.", () => LoadSparse<ISparseBinaryClassificationModel>(alone));

        // A regression model has another format, also in the other direction.
        AssertWord("UnknownFormat", () => Pipeline.Load<IRegressionModel>(new MemoryStream(dense)));
        AssertWord("UnknownFormat", () => SparsePipeline.Load<ISparseRegressionModel>(new MemoryStream(sparse)));
        AssertWord("UnknownFormat", () => SparseRidgeRegressionModel.Load(new MemoryStream(alone)));
        var ridge = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(1))
            .Fit(Dense(1, 2, 3, 5), [1, 2], cancellationToken: Token);
        AssertWord("UnknownFormat", () => LoadDense<IBinaryClassificationModel>(Save(ridge.Save)));
        var sparseRidge = Regressors.SparseRidge(1).Fit(Sparse(1, 2, 3, 5), [1, 2], cancellationToken: Token);
        AssertWord("UnknownFormat", () => LoadAlone(Save(sparseRidge.Save)));

        static void AssertNames(string method, Action action)
        {
            var error = Assert.Throws<FormatException>(action);
            Assert.StartsWith("UnsupportedContent. ", error.Message, StringComparison.Ordinal);
            Assert.EndsWith(method, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnUnknownModelFailsBeforeTheFirstByte()
    {
        var start = Pipeline.Start(Transforms.Standardize());
        var own = start.Then(new OwnClassifier()).Fit(Dense(1, 2, 3, 5), [0, 1], cancellationToken: Token);
        AssertNotSaved("UnknownStep. The model 'OwnModel'", own.Save);
        Assert.Throws<NotSupportedException>(() => own.TrainingData);
        AssertHasNoSavedForm(own.TryGetSavedTrainingData);
        var nested = start.Then(start.Then(Classifiers.Logistic(1))).Fit(Dense(1, 2, 3, 5), [0, 1], cancellationToken: Token);
        AssertNotSaved("UnknownStep. ", nested.Save);
        AssertHasNoSavedForm(nested.TryGetSavedTrainingData);

        var sparseStart = SparsePipeline.Start(Transforms.ScaleSparse());
        var ownSparse = sparseStart.Then(new OwnSparseClassifier()).Fit(Sparse(1, 2, 3, 5), [0, 1], cancellationToken: Token);
        AssertNotSaved("UnknownStep. The model 'OwnSparseModel'", ownSparse.Save);
        Assert.Throws<NotSupportedException>(() => ownSparse.TrainingData);
        AssertHasNoSavedForm(ownSparse.TryGetSavedTrainingData);
        var nestedSparse = sparseStart.Then(sparseStart.Then(Classifiers.Logistic(1)))
            .Fit(Sparse(1, 2, 3, 5), [0, 1], cancellationToken: Token);
        AssertNotSaved("UnknownStep. ", nestedSparse.Save);
        AssertHasNoSavedForm(nestedSparse.TryGetSavedTrainingData);

        AssertNotSaved("DimensionMismatch. ",
            new FittedClassificationPipeline<LogisticClassificationModel>(new([1], [1], null, null), SmallModel()).Save);
        AssertNotSaved("DimensionMismatch. ",
            new FittedSparseClassificationPipeline<LogisticClassificationModel>(new([1]), SmallModel()).Save);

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
        Check(DensePipeline().Save, (stream, limits) => Pipeline.LoadClassifier<IBinaryClassificationModel>(stream, limits));
        Check(SparsePipelineOf(SmallModel()).Save,
            (stream, limits) => SparsePipeline.LoadClassifier<ISparseBinaryClassificationModel>(stream, limits));
        Check(SmallModel().Save, (stream, limits) => LogisticClassificationModel.Load(stream, limits));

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
        var bytes = File("dense");
        for (var length = 0; length < bytes.Length; length++)
        {
            AssertWord("Truncated", () => Load("dense", bytes[..length]));
        }

        AssertWord("TrailingData", () => Load("dense", [.. bytes, 0]));
        for (var i = 0; i < bytes.Length; i++)
        {
            var changed = bytes.ToArray();
            changed[i] ^= 1;
            Assert.Throws<FormatException>(() => Load("dense", changed));
        }
    }

    // The word, the file, the place in it, the field and its new value. No value removes the field.
    public static TheoryData<string, string, string, string, string> ManifestChanges => new()
    {
        { "UnknownFormat", "dense", "", "format", "\"axiotypic.pipeline\"" },
        { "UnknownVersion", "dense", "", "version", "2" },
        { "UnknownField", "dense", "", "extra", "1" },
        { "MissingField", "dense", "", "labelRule", "" },
        { "MissingField", "dense", "", "elementType", "" },
        { "UnknownType", "dense", "", "elementType", "\"float32\"" },
        { "InvalidValue", "dense", "", "features", "0" },
        { "DimensionMismatch", "dense", "", "features", "3" },
        { "DimensionMismatch", "sparse", "", "features", "2147483647" },
        { "DimensionMismatch", "alone", "", "features", "1" },
        { "InvalidValue", "dense", "", "labelRule", "1" },
        { "UnknownField", "dense", "labelRule", "extra", "1" },
        { "MissingField", "dense", "labelRule", "positiveLabel", "" },
        { "MissingField", "dense", "labelRule", "negativeLabel", "" },
        { "MissingField", "dense", "labelRule", "threshold", "" },
        { "MissingField", "dense", "labelRule", "tieIsPositive", "" },
        { "InvalidValue", "dense", "labelRule", "positiveLabel", "\"NaN\"" },
        { "InvalidValue", "dense", "labelRule", "positiveLabel", "-1.5" },
        { "InvalidValue", "dense", "labelRule", "negativeLabel", "1e999" },
        { "InvalidValue", "dense", "labelRule", "threshold", "-0.1" },
        { "InvalidValue", "dense", "labelRule", "threshold", "1.1" },
        { "InvalidValue", "dense", "labelRule", "tieIsPositive", "0" },
        { "UnknownStep", "dense", "steps/1", "kind", "\"ridge\"" },
        { "UnknownStep", "dense", "steps/0", "kind", "\"wordCounter\"" },
        { "UnsupportedContent", "dense", "steps/1", "kind", "\"standardizer\"" },
        { "UnsupportedContent", "dense", "steps/0", "kind", "\"logistic\"" },
        { "UnknownField", "dense", "steps/0", "extra", "1" },
        { "InvalidReference", "dense", "steps/0", "means", "" },
        { "UnknownField", "sparse", "steps/0", "extra", "1" },
        { "InvalidReference", "sparse", "steps/0", "scales", "{\"array\":\"other\"}" },
        { "UnknownField", "alone", "steps/0", "extra", "1" },
        { "InvalidReference", "alone", "steps/0", "centers", "" },
        { "MissingField", "alone", "steps/0", "penalty", "" },
        { "InvalidValue", "alone", "steps/0", "penalty", "0" },
        { "InvalidValue", "alone", "steps/0", "penalty", "1e999" },
        { "MissingField", "alone", "steps/0", "centerLogOdds", "" },
        { "InvalidValue", "alone", "steps/0", "centerLogOdds", "\"Infinity\"" },
        { "MissingField", "alone", "steps/0", "iterations", "" },
        { "InvalidValue", "alone", "steps/0", "iterations", "-1" },
        { "InvalidValue", "alone", "steps/0", "iterations", "1.5" },
        { "MissingField", "alone", "steps/0", "errorBound", "" },
        { "InvalidValue", "alone", "steps/0", "errorBound", "-1e-9" },
        { "UnknownField", "share", "steps/1", "extra", "1" },
        { "MissingField", "share", "steps/1", "positiveShare", "" },
        { "MissingField", "share", "steps/1", "logOdds", "" },
        { "InvalidValue", "share", "steps/1", "positiveShare", "0" },
        { "InvalidValue", "share", "steps/1", "positiveShare", "1" },
        { "InvalidValue", "share", "steps/1", "positiveShare", "0.7500001" },
        { "InvalidValue", "share", "steps/1", "logOdds", "-1.0986122886681098" },
        { "InvalidValue", "share", "steps/1", "logOdds", "\"Infinity\"" },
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

        if (json.Length == 0)
        {
            Assert.True(node.AsObject().Remove(field));
        }
        else
        {
            node[field] = JsonNode.Parse(json);
        }

        AssertWord(word, () => Load(file, Raw(manifest.ToJsonString(), [.. arrays.Values])));
    }

    [Theory]
    [InlineData("""[]""")]
    [InlineData("""[{"kind":"standardizer"}]""")]
    [InlineData("""[{"kind":"positiveShare"}]""")]
    [InlineData("""[{"kind":"logistic"},{"kind":"standardizer"}]""")]
    [InlineData("""[{"kind":"standardizer"},{"kind":"sparseScaler"}]""")]
    [InlineData("""[{"kind":"standardizer"},{"kind":"sparseScaler"},{"kind":"logistic"}]""")]
    [InlineData("""[{"kind":"sparseScaler"},{"kind":"logistic"},{"kind":"logistic"}]""")]
    public void OtherOrdersOfTheStepsFail(string steps)
    {
        var bytes = Wrap("none", Start[..^1] + steps + "}", []);
        foreach (var file in new[] { "dense", "sparse", "alone" })
        {
            AssertWord("UnsupportedContent", () => Load(file, bytes));
        }
    }

    [Theory]
    [InlineData("derived")]
    [InlineData("rows")]
    public void TheTrainingDataValueMustMatchTheContent(string value)
    {
        foreach (var file in new[] { "dense", "sparse", "alone", "share" })
        {
            var (manifest, arrays) = Parts(File(file));
            manifest["trainingData"] = value;
            AssertWord("InvalidValue", () => Load(file, Raw(manifest.ToJsonString(), [.. arrays.Values])));
        }
    }

    [Fact]
    public void AnArrayWithBadValuesFailsWithItsWord()
    {
        Check<double>("InvalidValue", "dense", "scales", 0, 1);
        Check("InvalidValue", "dense", "means", 1, double.NaN);
        Check("InvalidValue", "sparse", "scales", double.Epsilon, 1);
        Check("InvalidValue", "alone", "slopes", 1, double.NaN);
        Check("InvalidValue", "alone", "centers", double.NegativeInfinity, 1);
        Check<double>("DimensionMismatch", "alone", "slopes", 1);
        Check<double>("DimensionMismatch", "alone", "centers", 1, 1, 1);
        Check<int>("UnknownType", "alone", "slopes", 1, 2);

        // Each value is finite, but the log odds for a row of zeros are not. No fit gives such a model.
        Check<double>("LimitExceeded", "alone", "centers", 1, double.MaxValue);

        static void Check<T>(string word, string file, string name, params T[] values) where T : unmanaged
        {
            var (manifest, arrays) = Parts(File(file));
            arrays[name] = Vector(name, values);
            AssertWord(word, () => Load(file, Raw(manifest.ToJsonString(), [.. arrays.Values])));
        }
    }

    [Theory]
    [InlineData("dense")]
    [InlineData("sparse")]
    [InlineData("alone")]
    public void AnInterceptThatIsTooLargeCostsLittle(string file)
    {
        // An exact sum cannot hold infinity. When the model once added it, a first slope of 2¹⁰⁰⁰ made the load allocate almost
        // 2 GB, and a first slope of 1 made it throw an OverflowException.
        foreach (var slope in new[] { Math.ScaleB(1, 1000), 1, Math.ScaleB(1, -10) })
        {
            foreach (var center in new[] { Math.ScaleB(1, 1023), double.MinValue })
            {
                var (manifest, arrays) = Parts(File(file));
                manifest["content"]!["steps"]!.AsArray()[^1]!["centerLogOdds"] = 0;
                arrays["centers"] = Vector("centers", 1, center);
                arrays["slopes"] = Vector("slopes", slope, 2);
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
        string[] names = ["dense", "sparse", "alone", "share"];
        var files = names.Select(name => (Name: name, Bytes: File(name), Arrays: Parts(File(name)).Arrays.Count)).ToArray();
        Tensor<double>[] queries = [Dense(1e200, -3), Dense(0, 0), Dense(1.7e308, -1.7e308)];
        var loads = 0;
        for (var round = 0; round < 3000; round++)
        {
            var (name, original, count) = files[round % files.Length];
            var bytes = original.ToArray();
            var arrays = bytes.Length - 32 - (2 * count * sizeof(double));
            var start = random.NextDouble() < 0.5 ? arrays : 8 + (int)BinaryPrimitives.ReadInt64LittleEndian(bytes);
            Change(bytes, start, 1 + (round % 3), random);
            object loaded;
            try
            {
                loaded = Load(name, bytes);
            }
            catch (FormatException)
            {
                continue;
            }

            loads++;
            foreach (var query in queries)
            {
                foreach (var predict in new Action[]
                {
                    () => (loaded as IBinaryClassificationModel)?.PredictLabels(query),
                    () => (loaded as ISparseBinaryClassificationModel)?.PredictLabels(Sparse(query)),
                })
                {
                    var error = Record.Exception(predict);
                    Assert.True(error is null or OverflowException, error?.ToString());
                }
            }
        }

        // Most changes to the manifest make it invalid, and most changes to a number do not.
        Assert.InRange(loads, 500, 2500);
    }

    // The three kinds of file, from a fit to dense and to sparse features.
    private static void CheckAll(LogisticClassifier classifier, Tensor<double> x, double[] y, Tensor<double> queries)
    {
        var alone = classifier.Fit(x, y, cancellationToken: Token);
        foreach (var model in new[] { alone, classifier.Fit(Sparse(x), y, cancellationToken: Token) })
        {
            var modelBytes = Save(model.Save);
            var loadedModel = LoadAlone(modelBytes);
            Assert.Equal(modelBytes, Save(loadedModel.Save));
            AssertSameModel(model, loadedModel);
            AssertSameDense(model, loadedModel, queries);
            AssertSameSparse(model, loadedModel, Sparse(queries));
        }

        var dense = Pipeline.Start(Transforms.Standardize()).Then(classifier).Fit(x, y, cancellationToken: Token);
        var bytes = Save(dense.Save);
        var loadedDense = LoadDense<LogisticClassificationModel>(bytes);
        Assert.Equal(bytes, Save(loadedDense.Save));
        AssertSameModel(dense.Model, loadedDense.Model);
        AssertSameDense(dense, loadedDense, queries);

        var sparse = SparsePipeline.Start(Transforms.ScaleSparse()).Then(classifier).Fit(Sparse(x), y, cancellationToken: Token);
        bytes = Save(sparse.Save);
        var loadedSparse = LoadSparse<LogisticClassificationModel>(bytes);
        Assert.Equal(bytes, Save(loadedSparse.Save));
        AssertSameModel(sparse.Model, loadedSparse.Model);
        AssertSameSparse(sparse, loadedSparse, Sparse(queries));
    }

    private static void AssertSameModel(LogisticClassificationModel expected, LogisticClassificationModel actual)
    {
        AssertSameBits([expected.Intercept, .. expected.Slopes], [actual.Intercept, .. actual.Slopes]);
        Assert.Equal((expected.FeatureCount, expected.Penalty, expected.Iterations, expected.ErrorBound),
            (actual.FeatureCount, actual.Penalty, actual.Iterations, actual.ErrorBound));
        var (rule, loaded) = (expected.LabelRule, actual.LabelRule);
        AssertSameBits([rule.PositiveLabel, rule.NegativeLabel, rule.Threshold],
            [loaded.PositiveLabel, loaded.NegativeLabel, loaded.Threshold]);
        Assert.Equal(rule.TieIsPositive, loaded.TieIsPositive);
    }

    private static void AssertSameDense(IBinaryClassificationModel expected, IBinaryClassificationModel actual, Tensor<double> rows)
    {
        AssertSameBits(expected.PredictLogOdds(rows), actual.PredictLogOdds(rows));
        AssertSameBits(expected.PredictProbabilities(rows), actual.PredictProbabilities(rows));
        AssertSameBits(expected.PredictLabels(rows), actual.PredictLabels(rows));
    }

    private static void AssertSameSparse(ISparseBinaryClassificationModel expected, ISparseBinaryClassificationModel actual,
        SparseMatrix<double> rows)
    {
        AssertSameBits(expected.PredictLogOdds(rows), actual.PredictLogOdds(rows));
        AssertSameBits(expected.PredictProbabilities(rows), actual.PredictProbabilities(rows));
        AssertSameBits(expected.PredictLabels(rows), actual.PredictLabels(rows));
    }

    private static void AssertSmallModel(LogisticClassificationModel model)
    {
        Assert.Equal((2, 2, 3, 4, 1e-9), (model.FeatureCount, model.Intercept, model.Penalty, model.Iterations, model.ErrorBound));
        Assert.Equal([0.5, 2], model.Slopes.ToArray());
        Assert.Equal(s_rule, model.LabelRule);
    }

    private static LogisticClassificationModel SmallModel() => new(0.5, [1, -1], [0.5, 2], s_rule, 3, 4, 1e-9);

    private static FittedClassificationPipeline<LogisticClassificationModel> DensePipeline() => new(new([10, 20], [2, 0.5], null, null), SmallModel());

    private static FittedSparseClassificationPipeline<TModel> SparsePipelineOf<TModel>(TModel model)
        where TModel : ISparseBinaryClassificationModel => new(new([2, 0.5]), model);

    private static byte[] File(string name) => name switch
    {
        "dense" => Save(DensePipeline().Save),
        "sparse" => Save(SparsePipelineOf(SmallModel()).Save),
        "alone" => Save(SmallModel().Save),
        _ => Save(SparsePipelineOf(new PositiveShareClassificationModel(2, s_rule, 0.75, 1.0986122886681098)).Save),
    };

    private static object Load(string name, byte[] bytes) => name switch
    {
        "dense" => LoadDense<IBinaryClassificationModel>(bytes),
        "alone" => LoadAlone(bytes),
        _ => LoadSparse<ISparseBinaryClassificationModel>(bytes),
    };

    private static byte[] Save(Action<Stream, SavedFileLimits?> save)
    {
        using var stream = new MemoryStream();
        save(stream, null);
        return stream.ToArray();
    }

    private static FittedClassificationPipeline<TModel> LoadDense<TModel>(byte[] bytes) where TModel : IBinaryClassificationModel
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return Pipeline.LoadClassifier<TModel>(stream);
    }

    private static FittedSparseClassificationPipeline<TModel> LoadSparse<TModel>(byte[] bytes)
        where TModel : ISparseBinaryClassificationModel
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return SparsePipeline.LoadClassifier<TModel>(stream);
    }

    private static LogisticClassificationModel LoadAlone(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return LogisticClassificationModel.Load(stream);
    }

    // Two columns.
    private static Tensor<double> Dense(params double[] values) => Tensor.Create(values, [values.Length / 2, 2]);

    private static SparseMatrix<double> Sparse(params double[] values) => Sparse(Dense(values));

    private static SparseMatrix<double> Sparse(Tensor<double> values) => SparseMatrix.FromDense<double>(values);

    private sealed class OwnClassifier : BinaryClassifier<OwnModel>
    {
        protected override OwnModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
            FitOptions options, CancellationToken cancellationToken) => new(LabelRule);
    }

    private sealed class OwnModel(LabelRule labelRule) : BinaryClassificationModel(2, labelRule)
    {
        protected override void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
            destination.Clear();
    }

    private sealed class OwnSparseClassifier : ISparseBinaryClassifier<OwnSparseModel>
    {
        public LabelRule LabelRule { get; } = new();

        public OwnSparseModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => new();
    }

    private sealed class OwnSparseModel : ISparseBinaryClassificationModel
    {
        public int FeatureCount => 2;

        public LabelRule LabelRule { get; } = new();

        public double[] PredictLogOdds(SparseMatrix<double> features) => new double[features.RowCount];

        public void PredictLogOddsInto(SparseMatrix<double> features, Span<double> destination) => destination.Clear();

        public double[] PredictProbabilities(SparseMatrix<double> features) => new double[features.RowCount];

        public void PredictProbabilitiesInto(SparseMatrix<double> features, Span<double> destination) => destination.Clear();

        public double[] PredictLabels(SparseMatrix<double> features) => new double[features.RowCount];

        public void PredictLabelsInto(SparseMatrix<double> features, Span<double> destination) => destination.Clear();
    }
}
