// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Buffers.Binary;
using System.Numerics;
using System.Numerics.Tensors;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Numerics.Serialization;
using static Axiotypic.MachineLearning.SavedFiles;

namespace Axiotypic.MachineLearning;

public sealed class SavedPipelineTests
{
    // Version 2 of the format, written out by hand. Every later version of the library must still read it, and version 1.
    private const string Start =
        """{"format":"axiotypic.pipeline","version":2,"features":1,"elementType":"float64","steps":[""" +
        """{"kind":"standardizer","means":{"array":"means"},"scales":{"array":"scales"}},""";

    private const string MeanStep = """{"kind":"mean","mean":2.5}]}""";

    private const string RidgeStep =
        """{"kind":"ridge","penalty":3,"penalizeIntercept":false,"coefficients":{"array":"coefficients"}""" +
        ""","fastPath":true,"interceptResolved":true,"solution":{"numerators":""" +
        """{"starts":{"array":"solution.numerators.starts"},"bytes":{"array":"solution.numerators"}}""" +
        ""","exponents":{"array":"solution.exponents"},"denominators":""" +
        """{"starts":{"array":"solution.denominators.starts"},"bytes":{"array":"solution.denominators"}}""" +
        ""","denominatorOf":{"array":"solution.denominatorOf"}}}]}""";

    private const string UnsolvedRidgeStep =
        """{"kind":"ridge","penalty":2,"penalizeIntercept":false,"coefficients":{"array":"coefficients"}""" +
        ""","fastPath":true,"interceptResolved":false,"sums":{"observations":2,"values":""" +
        """{"starts":{"array":"sums.values.starts"},"bytes":{"array":"sums.values"}}""" +
        ""","exponents":{"array":"sums.exponents"}}}]}""";

    private const string LeastSquaresStep =
        """{"kind":"ordinaryLeastSquares","responseOrigin":0,"responseExponent":1""" +
        ""","coefficients":{"array":"coefficients"},"weights":{"array":"weights"}""" +
        ""","origins":{"array":"origins"},"exponents":{"array":"exponents"}}]}""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AFileHasTheDocumentedText()
    {
        SavedArray[] arrays = [Vector<double>("means", 4), Vector<double>("scales", 2)];
        var expected = Wrap("none", Start + MeanStep, arrays);
        var model = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Mean())
            .Fit(Matrix(1, 2, 6), [2, 3], cancellationToken: Token);

        Assert.Equal(expected, Save(model));
        Assert.Equal(SavedTrainingData.None, model.TrainingData);
        var loaded = Load<MeanRegressionModel>(expected);
        Assert.Equal([2.5], loaded.Predict(Matrix(1, 9)));
        Assert.Equal(SavedTrainingData.None, loaded.TrainingData);
    }

    [Fact]
    public void TheStartOfAFileSaysWhatItHolds()
    {
        SavedArray[] arrays = [Vector<double>("means", 4), Vector<double>("scales", 2)];
        Check(1, SavedTrainingData.None, Wrap("none", VersionOne(Start + MeanStep), arrays));
        Check(2, SavedTrainingData.None, Wrap("none", Start + MeanStep, arrays));
        Check(2, SavedTrainingData.Derived, Save(Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(1))
            .Fit(Matrix(1, 2, 6), [2, 3], cancellationToken: Token)));

        static void Check(int version, SavedTrainingData trainingData, byte[] bytes)
        {
            using var stream = new MemoryStream(bytes);
            var info = SavedFileInfo.Read(stream);
            Assert.Equal(("axiotypic.pipeline", version, trainingData, bytes.Length),
                (info.Format, info.Version, info.TrainingData, info.Length));
        }
    }

    [Fact]
    public void ASolvedRidgeFileHasTheDocumentedText()
    {
        // Intercept 3/1, slope 2/3 and one denominator for each.
        SavedArray[] arrays =
        [
            Vector<double>("means", 4),
            Vector<double>("scales", 2),
            Vector<double>("coefficients", 3, 2.0 / 3),
            Vector<long>("solution.numerators.starts", 0, 1),
            Vector<byte>("solution.numerators", 3, 1),
            Vector<int>("solution.exponents", 0, 1),
            Vector<long>("solution.denominators.starts", 0, 1),
            Vector<byte>("solution.denominators", 1, 3),
            Vector<int>("solution.denominatorOf", 0, 1),
        ];
        var bytes = Wrap("derived", Start + RidgeStep, arrays);
        var loaded = Load<RidgeRegressionModel>(bytes);

        Assert.Equal(3, loaded.Model.Intercept);
        Assert.Equal([2.0 / 3], loaded.Model.Slopes.ToArray());
        Assert.Equal(3, loaded.Model.Penalty);
        Assert.False(loaded.Model.PenalizeIntercept);
        Assert.Equal(SavedTrainingData.Derived, loaded.TrainingData);
        // 3 + 2/3 × (−4.5) is 0, which only the exact fractions give.
        Assert.Equal([0, 4], loaded.Predict(Matrix(1, -5, 7)));
        Assert.Equal(bytes, Save(loaded));
    }

    [Fact]
    public void AnUnsolvedRidgeFileHasTheDocumentedText()
    {
        // The rows are (-1, 1) and (1, 3), so Σy = 4, Σx = 0, nΣxy = 4 and Σx² = 2. Each is an odd integer, or zero,
        // times a power of two.
        SavedArray[] arrays =
        [
            Vector<double>("means", 4),
            Vector<double>("scales", 2),
            Vector("coefficients", 2, 0.5),
            Vector<long>("sums.values.starts", 0, 1, 2, 3),
            Vector<byte>("sums.values", 1, 0, 1, 1),
            Vector("sums.exponents", 2, 0, 2, 1),
        ];
        var bytes = Wrap("derived", Start + UnsolvedRidgeStep, arrays);
        var loaded = Load<RidgeRegressionModel>(bytes);

        Assert.Equal(bytes, Save(loaded));
        Assert.Equal((false, true), State(loaded.Model));
        // 2 + 0.5 × (−4) cancels, so the model solves from the sums.
        Assert.Equal([3, 0], loaded.Predict(Matrix(1, 8, -4)));
        Assert.Equal((true, false), State(loaded.Model));
    }

    [Fact]
    public void AWeightedRidgeFileHasTheDocumentedText()
    {
        // The rows are (-1, 1) and (1, 3), each with weight 2, so Σwy = 8, Σwx = 0, W Σwxy = 4 × 4 and Σwx² = 4. The total
        // weight, 4, comes last.
        SavedArray[] arrays =
        [
            Vector<double>("means", 4),
            Vector<double>("scales", 2),
            Vector("coefficients", 2, 0.5),
            Vector<long>("sums.values.starts", 0, 1, 2, 3, 4),
            Vector<byte>("sums.values", 1, 0, 1, 1, 1),
            Vector("sums.exponents", 3, 0, 4, 2, 2),
        ];
        var step = UnsolvedRidgeStep.Replace("\"penalty\":2", "\"penalty\":4", StringComparison.Ordinal)
            .Replace("\"observations\":2", "\"observations\":2,\"weighted\":true", StringComparison.Ordinal);
        var bytes = Wrap("derived", Start + step, arrays);
        var loaded = Load<RidgeRegressionModel>(bytes);
        Assert.Equal(bytes, Save(loaded));

        var fitted = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(4))
            .FitWeighted(Matrix(1, 2, 6), [1, 3], [2, 2], cancellationToken: Token);

        // The first coefficients of a fit go through √2, so they can round. Everything else is exact.
        var (manifest, saved) = Parts(Save(fitted));
        Assert.Equal(0.5, ((SavedArray<double>)saved["coefficients"]).Values.Span[1], 1e-15);
        saved["coefficients"] = Vector("coefficients", 2, 0.5);
        Assert.Equal(bytes, Raw(manifest.ToJsonString(), [.. saved.Values]));
        Assert.Equal([3, 0], fitted.Predict(Matrix(1, 8, -4)));
        Assert.Equal([3, 0], loaded.Predict(Matrix(1, 8, -4)));
        Assert.Equal((true, false), State(loaded.Model));

        // Version 1 had no such field.
        AssertWord("UnknownField", () => Load<IRegressionModel>(Wrap("derived", VersionOne(Start + step), arrays)));
    }

    [Fact]
    public void AVersionOneFileLoadsAndIsSavedAsVersionTwo()
    {
        SavedArray[] scaling = [Vector<double>("means", 4), Vector<double>("scales", 2)];
        Check(MeanStep, "none", scaling, 2.5);
        Check(LeastSquaresStep, "none", [.. scaling, Vector<double>("coefficients", 2, 1), Vector("weights", 1, 0.5),
            Vector<double>("origins", 0, 0), Vector("exponents", 0, 0)], 6);
        Check(UnsolvedRidgeStep, "derived", [.. scaling, Vector("coefficients", 2, 0.5),
            Vector<long>("sums.values.starts", 0, 1, 2, 3), Vector<byte>("sums.values", 1, 0, 1, 1),
            Vector("sums.exponents", 2, 0, 2, 1)], 4);
        Check(RidgeStep, "derived", [.. scaling, Vector("coefficients", 3, 2.0 / 3),
            Vector<long>("solution.numerators.starts", 0, 1), Vector<byte>("solution.numerators", 3, 1),
            Vector<int>("solution.exponents", 0, 1), Vector<long>("solution.denominators.starts", 0, 1),
            Vector<byte>("solution.denominators", 1, 3), Vector<int>("solution.denominatorOf", 0, 1)], 3 + 8.0 / 3);

        static void Check(string step, string trainingData, SavedArray[] arrays, double prediction)
        {
            var loaded = Load<IRegressionModel>(Wrap(trainingData, VersionOne(Start + step), arrays));
            Assert.Equal(Wrap(trainingData, Start + step, arrays), Save(loaded));
            Assert.Equal([prediction], loaded.Predict(Matrix(1, 12)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AWeightedRidgeModelComesBackWithItsPredictions(bool penalizeIntercept)
    {
        foreach (var (penalty, x, y, queries) in s_ridge.Values)
        {
            double[] weights = [.. y.Select((_, row) => 0.1 + row / 2 * 0.7)];
            CheckRidge(WithoutScaling(Regressors.Ridge(penalty, penalizeIntercept)
                .FitWeighted(x, y, weights, cancellationToken: Token)), queries);
        }
    }

    [Theory]
    [InlineData(1e-307, 1e-300, 1e-300, 1e-300)]
    [InlineData(1e307, 1e300, 1e-300, 1)]
    [InlineData(1e307, 1e-300, 1e150, 1e300)]
    [InlineData(1e307, 1e300, 1e300, 1e300)]
    [InlineData(1e-307, 1e300, 1e-150, 0)]
    public void AWeightedRidgeModelCanHaveExtremeSums(double weight, double penalty, double feature, double constant)
    {
        // Weights add two factors to each sum, so its bits can lie further from the unit bit than without them. A penalized
        // constant column of the same size adds two more.
        var x = Matrix(3, -feature, feature / 3, constant, feature, 0, constant, 0, -feature / 7, constant, 0, feature,
            constant);
        var plan = Regressors.Ridge(penalty, penalizeIntercept: true);
        double[] weights = [weight, weight / 3, weight * 0.7, weight / 7];
        var model = WithoutScaling(plan.FitWeighted(x, [1e-3, -1e-3, 1e-3, 1e-3], weights, cancellationToken: Token));
        CheckRidge(model, Matrix(3, feature, feature, constant, 0, feature, constant));
    }

    [Fact]
    public void ATotalWeightThatIsNotValidFails()
    {
        var (_, x, y, _) = s_ridge["opposing slopes"];
        var bytes = Save(WithoutScaling(Regressors.Ridge(4).FitWeighted(x, y, [.. y.Select(_ => 3.0)], cancellationToken: Token)));

        // The last of the values is 3 × 6 = 9 × 2. A large penalty on the intercept could hide a negative total from the
        // other checks.
        var hidden = Save(WithoutScaling(Regressors.Ridge(1000, penalizeIntercept: true)
            .FitWeighted(x, y, [.. y.Select(_ => 3.0)], cancellationToken: Token)));
        AssertWord("InvalidValue", () => Load<IRegressionModel>(Change("sums.values", array => array[^1] = 0xF7, hidden)));
        AssertWord("InvalidValue", () => Load<IRegressionModel>(Change("sums.values", array => array[^1] = 0xF7)));
        AssertWord("DimensionMismatch", () => Load<IRegressionModel>(ChangeField(sums => sums.Remove("weighted"))));
        AssertWord("InvalidValue", () => Load<IRegressionModel>(ChangeField(sums => sums["weighted"] = false)));
        AssertWord("InvalidValue", () => Load<IRegressionModel>(ChangeField(sums => sums["weighted"] = 1)));

        byte[] Change(string name, Action<byte[]> change, byte[]? file = null)
        {
            var (manifest, arrays) = Parts(file ?? bytes);
            var values = ((SavedArray<byte>)arrays[name]).Values.ToArray();
            change(values);
            arrays[name] = Vector(name, values);
            return Raw(manifest.ToJsonString(), [.. arrays.Values]);
        }

        byte[] ChangeField(Action<JsonObject> change)
        {
            var (manifest, arrays) = Parts(bytes);
            change(manifest["content"]!["steps"]![1]!["sums"]!.AsObject());
            return Raw(manifest.ToJsonString(), [.. arrays.Values]);
        }
    }

    [Fact]
    public void ALeastSquaresFileHasTheDocumentedText()
    {
        SavedArray[] arrays =
        [
            Vector<double>("means", 4),
            Vector<double>("scales", 2),
            Vector<double>("coefficients", 2, 1),
            Vector("weights", 1, 0.5),
            Vector<double>("origins", 0, 0),
            Vector("exponents", 0, 0),
        ];
        var bytes = Wrap("none", Start + LeastSquaresStep, arrays);
        var loaded = Load<OrdinaryLeastSquaresRegressionModel>(bytes);

        Assert.Equal(bytes, Save(loaded));
        Assert.Equal(2, loaded.Model.Intercept);
        Assert.Equal([1], loaded.Model.Slopes.ToArray());
        Assert.Equal([6, 1], loaded.Predict(Matrix(1, 12, 2)));
    }

    [Fact]
    public void TheStepsKeepTheirPublicValuesAndFeatureOrder()
    {
        var x = Matrix(2, 1, 10, 2, 40, 4, 20, 8, 50);
        double[] y = [1, 5, 2, 7];
        var start = Pipeline.Start(Transforms.Standardize());
        var ridge = start.Then(Regressors.Ridge(0.5, penalizeIntercept: true)).Fit(x, y, cancellationToken: Token);
        var loaded = Reload(ridge);
        Assert.Equal(ridge.Standardizer.Means.ToArray(), loaded.Standardizer.Means.ToArray());
        Assert.Equal(ridge.Standardizer.Scales.ToArray(), loaded.Standardizer.Scales.ToArray());
        Assert.Equal(ridge.Model.Slopes.ToArray(), loaded.Model.Slopes.ToArray());
        Assert.Equal(ridge.Model.Intercept, loaded.Model.Intercept);
        Assert.Equal(0.5, loaded.Model.Penalty);
        Assert.True(loaded.Model.PenalizeIntercept);

        // The two features have different effects, so a swap would show.
        AssertSamePredictions(ridge, loaded, Matrix(2, 3, 30, 30, 3));
        Assert.NotEqual(loaded.Predict(Matrix(2, 3, 30)), loaded.Predict(Matrix(2, 30, 3)));
        Assert.Throws<ArgumentException>(() => loaded.Predict(Matrix(1, 3)));
        Assert.Throws<ArgumentException>(() => loaded.Predict(Matrix(3, 3, 30, 1)));

        var leastSquares = start.Then(Regressors.OrdinaryLeastSquares()).Fit(x, y, cancellationToken: Token);
        var loadedLeastSquares = Reload(leastSquares);
        Assert.Equal(SavedTrainingData.None, loadedLeastSquares.TrainingData);
        Assert.Equal(leastSquares.Model.Slopes.ToArray(), loadedLeastSquares.Model.Slopes.ToArray());
        Assert.Equal(leastSquares.Model.Intercept, loadedLeastSquares.Model.Intercept);
        AssertSamePredictions(leastSquares, loadedLeastSquares, Matrix(2, 3, 30, 1e300, -1e300, 0, 0));
    }

    [Fact]
    public void LeastSquaresKeepsBothPartsOfASplitResponse()
    {
        // The responses span too wide a range for one scale, so the predictor holds a second set of weights.
        double[] y = [1e200, -1e200, 1e-200, -1e-200];
        var model = Regressors.OrdinaryLeastSquares().Fit(Matrix(2, 1, 0, -1, 0, 0, 1, 0, -1), y, cancellationToken: Token);
        Assert.NotNull(model.Predictor.Estimates.SmallWeights);
        var pipeline = WithoutScaling(model);
        AssertSamePredictions(pipeline, Reload(pipeline), Matrix(2, 0, 1, 1, 0, 0, -3, 1e-300, 7));
    }

    [Theory]
    [InlineData(0, 5 * double.Epsilon)]
    [InlineData(9007199254740992, 9007199254740994)]
    [InlineData(-double.MaxValue, 0)]
    public void TheStandardizerKeepsItsUnroundedState(double a, double b)
    {
        var model = Pipeline.Start(Transforms.Standardize()).Then(Regressors.OrdinaryLeastSquares())
            .Fit(Matrix(1, a, b, a, b), [1, 2, 1, 3], cancellationToken: Token);
        var loaded = Reload(model);
        Assert.Equal(model.Standardizer.Means.ToArray(), loaded.Standardizer.Means.ToArray());
        Assert.Equal(model.Standardizer.Scales.ToArray(), loaded.Standardizer.Scales.ToArray());
        AssertSamePredictions(model, loaded, Matrix(1, a, b, (a / 2) + (b / 2)));
    }

    [Fact]
    public void ARidgeModelOfConstantFeaturesSavesOnlyItsMean()
    {
        var model = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(2))
            .Fit(Matrix(2, 1, 2, 1, 2, 1, 2), [1, 2, 6], cancellationToken: Token);
        Assert.Equal(SavedTrainingData.None, model.TrainingData);
        var loaded = Reload(model);
        Assert.Equal(3, loaded.Model.Intercept);
        Assert.Equal([0, 0], loaded.Model.Slopes.ToArray());
        AssertSamePredictions(model, loaded, Matrix(2, 5, 5));
    }

    // The data of the tests in RidgeQueryTests, RidgeSlopeTests, RidgeBlockIntegrationTests, CoupledRidgeTests and
    // DuplicateRidgeTests, with the queries that need the exact solution.
    public static TheoryData<string, bool> RidgeExamples
    {
        get
        {
            var data = new TheoryData<string, bool>();
            foreach (var name in s_ridge.Keys)
            {
                data.Add(name, false);
                data.Add(name, true);
            }

            return data;
        }
    }

    private static readonly double s_large = Math.ScaleB(1, 100);
    private static readonly double s_huge = Math.ScaleB(1, 1000);

    private static readonly Dictionary<string, (double Penalty, Tensor<double> X, double[] Y, Tensor<double> Queries)> s_ridge = new()
    {
        ["opposing slopes"] = (4, Matrix(2, -1, 0, 1, 0, 0, -1, 0, 1, 0, 0, 0, 0),
            [-3 * s_large, 3 * s_large, -s_large, s_large, 1, 1], Matrix(2, 0.25, -0.75, 0, 0, -0.25, 0.75, 1, 0)),
        ["large queries"] = (4, Matrix(2, -1, 0, 1, 0, 0, -1, 0, 1, -1, -3, 1, 3, 0, 0, 0, 0),
            [-3, 3, -1, 1, -2, 2, 9, 9], Matrix(2, s_huge, -3 * s_huge, -s_huge, 3 * s_huge, 1, 1)),
        ["proportional columns"] = (4, Matrix(3, -1, -1, 0, 1, 1, 0, 0, 0, -1, 0, 0, 1, 0, 0, 0, 0, 0, 0),
            [-2, 2, -1, 1, 4, 4], Matrix(3, 2 * s_large, 0, -3 * s_large, 0, -2 * s_large, 3 * s_large, 1, 2, 3)),
        ["uneven proportional columns"] = (4,
            Matrix(3, -1.5, -4.5, 0, 1.5, 4.5, 0, 0, 0, -1, 0, 0, 1, 0, 0, 0, 0, 0, 0),
            [-2, 2, -1, 1, 4, 4], Matrix(3, 1, 0, -3, 3 * s_large, -s_large, 0, 1, 2, 3)),
        ["refined intercept"] = (1, Matrix(2, 1, 0, 2, 0, 0, -1, 0, 1), [0, 6, -3, 3],
            Matrix(2, 0, 0, 1, 0, 3 * s_large, -4 * s_large)),
        ["shifted large slope"] = (2, Matrix(2, 0, -1, 2, 1, 1, -1, 1, 1, 1, -1, 1, 1),
            [-2e40, 2e40, 1e40, -1e40, -1, 1], Matrix(2, 1, 1, 0, 0, 1, 0, 1, -1)),
        ["underflowing slope"] = (2, Matrix(2, -1, 0, 0, -1e200, 1, 0, 0, 1e200), [-1e40, -1e-200, 1e40, 1e-200],
            Matrix(2, 0, 1e200, 0, -1e200, 1, 0)),
        ["constant columns"] = (2,
            Matrix(5, -1, 2, 2, -1, -3, 1, 2, 2, -1, -3, 0, 0, 2, -1, 0, 0, 4, 2, -1, -6, 0, 2, 2, -2, -3,
                0, 2, 2, 0, -3, 0, 0, 2, -2, 0, 0, 4, 2, 0, -6, 0, 2, 2, -1, -3),
            [-1e40, 1e40, -14, 14, -6, 6, -16, 16, 0],
            Matrix(5, 0, 3 * Math.ScaleB(1, 1022), 2, 1, Math.ScaleB(1, 1023), 0, 1, 2, 2, 1)),
        ["constant fit"] = (2, Matrix(2, -1, 3, 1, 3, -1, 3, 1, 3), [1, 1, 5, 5], Matrix(2, s_huge, 1, 0, 0, 1, -s_huge)),
        ["ordinary"] = (0.1, Matrix(2, 0.1, 1.7, 0.4, -0.3, 1.9, 0.8, 2.2, 0.6, -1.3, 0.2), [0.3, 1.1, 2.4, -0.7, 0.9],
            Matrix(2, 0.5, 0.5, 0, 0, 1e-300, 1e-300, -3, 1e10)),
    };

    [Theory]
    [MemberData(nameof(RidgeExamples))]
    public void ARidgeModelKeepsItsBitsBeforeAndAfterItSolvesAgain(string name, bool penalizeIntercept)
    {
        var (penalty, x, y, queries) = s_ridge[name];
        var model = Regressors.Ridge(penalty, penalizeIntercept).Fit(x, y, cancellationToken: Token);
        var pipeline = WithoutScaling(model);
        CheckRidge(pipeline, queries);
    }

    [Fact]
    public void TheExamplesReachEveryState()
    {
        var states = new HashSet<(bool Solution, bool Sums)>();
        foreach (var (penalty, x, y, queries) in s_ridge.Values)
        {
            var model = Regressors.Ridge(penalty).Fit(x, y, cancellationToken: Token);
            states.Add(State(model));
            _ = model.Predict(queries);
            states.Add(State(model));
        }

        Assert.Equal(new HashSet<(bool, bool)> { (true, false), (false, true) }, states);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(false)]
    [InlineData(true)]
    public void AWideModelKeepsItsBitsThroughBothLaterSolves(bool penalizeIntercept)
    {
        // From RidgeBlockIntegrationTests. The solve of 64 coupled slopes is not exact, so a third one can follow.
        const int size = 64;
        const int rows = 2 * (size + 2);
        var x = Tensor.Create(new double[rows * (size + 1)], [rows, size + 1]);
        var y = new double[rows];
        for (var j = 0; j <= size; j++)
        {
            x[2 * j, j] = -1;
            x[2 * j + 1, j] = 1;
            if (j > 0)
            {
                x[rows - 2, j] = -1;
                x[rows - 1, j] = 1;
            }
        }

        (y[0], y[1], y[2], y[3]) = (-1e40, 1e40, -1, 1);
        var pipeline = WithoutScaling(Regressors.Ridge(2, penalizeIntercept).Fit(x, y, cancellationToken: Token));
        Assert.Equal((false, true), State(pipeline.Model));

        // The slopes are 65/132 and -1/132. Their products nearly cancel.
        var query = Tensor.Create(new double[size + 1], [1, size + 1]);
        query[0, 1] = Math.ScaleB(1, 1016);
        query[0, 2] = (size + 1) * query[0, 1] * (1 + Math.ScaleB(1, -40));
        CheckRidge(pipeline, query);
        Assert.Equal((true, true), State(pipeline.Model));

        // The exact result is 2^53 + 1, halfway between two doubles. Only an exact solve can show that it is a tie.
        query[0, 1] = Math.ScaleB(1, 90);
        query[0, 2] = 65 * query[0, 1];
        query[0, 3] = -132 * Math.ScaleB(1, 53);
        query[0, 4] = -132;
        CheckRidge(pipeline, query);
        Assert.Equal((true, false), State(pipeline.Model));
        Assert.Equal(Math.ScaleB(1, 53), pipeline.Predict(query)[0]);
    }

    [Fact]
    public void AStandardizedPipelineSolvesAgainAfterAReload()
    {
        // A factorial design has means of 0 and scales of 1. The slopes are 2 and 2/3, so they cancel on the first row.
        double[] x = [-1, -1, -1, 1, 1, -1, 1, 1, -1, -1, -1, 1, 1, -1, 1, 1];
        var y = new double[8];
        for (var i = 0; i < 8; i++)
        {
            y[i] = 1 + (3 * x[2 * i]) + x[(2 * i) + 1];
        }

        var model = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(4))
            .Fit(Matrix(2, x), y, cancellationToken: Token);
        Assert.Equal(SavedTrainingData.Derived, model.TrainingData);
        Assert.Equal((false, true), State(model.Model));
        var loaded = Reload(model);
        var query = Matrix(2, s_large, -3 * s_large);
        Assert.Equal([1], loaded.Predict(query));
        Assert.Equal((true, false), State(loaded.Model));
        CheckRidge(model, query);
    }

    [Fact]
    public void AFittedModelDoesNotKeepEntriesOfAProportionalRow()
    {
        var model = Regressors.Ridge(4).Fit(Matrix(3, -0.3, -0.9, 0, 0.3, 0.9, 0, 0, 0, -1, 0, 0, 1),
            [-2, 2, -1, 1], cancellationToken: Token);
        var columns = Assert.IsType<RidgeStatistics>(model.Coefficients!.TakeSnapshot().Statistics).Groups;
        // 0.9 and 0.3 are not exact, so whether they are proportional depends on their rounding. Both cases are safe.
        foreach (var reference in columns.References ?? [])
        {
            Assert.NotEqual(0.3, Math.Abs(reference));
            Assert.NotEqual(0.9, Math.Abs(reference));
        }

        var exact = Regressors.Ridge(4).Fit(Matrix(3, -1.25, -3.75, 0, 1.25, 3.75, 0, 0, 0, -1, 0, 0, 1),
            [-2, 2, -1, 1], cancellationToken: Token);
        columns = Assert.IsType<RidgeStatistics>(exact.Coefficients!.TakeSnapshot().Statistics).Groups;
        Assert.Equal([-1, -3, 0], Assert.IsType<double[]>(columns.References));
    }

    [Fact]
    public async Task OtherThreadsCanPredictDuringASave()
    {
        var (penalty, x, y, queries) = s_ridge["opposing slopes"];
        var expected = Regressors.Ridge(penalty).Fit(x, y, cancellationToken: Token).Predict(queries);
        var states = new HashSet<(bool, bool)>();
        var limit = TimeSpan.FromSeconds(30);
        for (var round = 0; round < 200; round++)
        {
            var model = WithoutScaling(Regressors.Ridge(penalty).Fit(x, y, cancellationToken: Token));
            using var barrier = new Barrier(3);

            // Three threads must meet. Do not take the other two from the pool, because other tests can keep it busy.
            var saves = Enumerable.Range(0, 2).Select(_ => Task.Factory.StartNew(() =>
            {
                Assert.True(barrier.SignalAndWait(limit, Token));
                return Save(model);
            }, Token, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
            Assert.True(barrier.SignalAndWait(limit, Token));
            Assert.Equal(expected, model.Predict(queries));
            foreach (var bytes in await Task.WhenAll(saves))
            {
                var loaded = Load<RidgeRegressionModel>(bytes);
                _ = states.Add(State(loaded.Model));
                Assert.Equal(expected, loaded.Predict(queries));
            }
        }

        // Each file holds the sums or the solution, and never a part of either.
        Assert.Subset(new HashSet<(bool, bool)> { (false, true), (true, false) }, states);
    }

    [Fact]
    public void LoadChecksTheTypeOfTheModel()
    {
        var bytes = Save(SmallRidge());
        Assert.IsType<RidgeRegressionModel>(Load<IRegressionModel>(bytes).Model);
        Assert.IsType<RidgeRegressionModel>(Load<RegressionModel>(bytes).Model);
        AssertWord("UnsupportedContent", () => Load<MeanRegressionModel>(bytes));
    }

    [Fact]
    public void APipelineSaysBeforeASaveWhatItsFileKeeps()
    {
        var x = Matrix(1, 1, 2, 4);
        double[] y = [1, 2, 4];
        var start = Pipeline.Start(Transforms.Standardize());
        var ridge = start.Then(Regressors.Ridge(1)).Fit(x, y, cancellationToken: Token);
        AssertForeseesTrainingData(SavedTrainingData.Derived, ridge.TryGetSavedTrainingData, ridge.Save);
        var leastSquares = start.Then(Regressors.OrdinaryLeastSquares()).Fit(x, y, cancellationToken: Token);
        AssertForeseesTrainingData(SavedTrainingData.None, leastSquares.TryGetSavedTrainingData, leastSquares.Save);
        var mean = start.Then(Regressors.Mean()).Fit(x, y, cancellationToken: Token);
        AssertForeseesTrainingData(SavedTrainingData.None, mean.TryGetSavedTrainingData, mean.Save);

        // The answer depends on the fit and not only on the type of the model. This ridge fit keeps only the mean.
        var constant = start.Then(Regressors.Ridge(1)).Fit(Matrix(1, 5, 5, 5), y, cancellationToken: Token);
        AssertForeseesTrainingData(SavedTrainingData.None, constant.TryGetSavedTrainingData, constant.Save);
    }

    [Fact]
    public void AnUnknownModelFailsBeforeTheFirstByte()
    {
        var x = Matrix(1, 1, 2, 4);
        double[] y = [1, 2, 3];
        var start = Pipeline.Start(Transforms.Standardize());
        var own = start.Then(new OwnRegressor()).Fit(x, y, cancellationToken: Token);
        AssertNotSaved("UnknownStep. The model 'OwnModel'", own);
        Assert.Throws<NotSupportedException>(() => own.TrainingData);
        AssertHasNoSavedForm(own.TryGetSavedTrainingData);

        var nested = start.Then(start.Then(Regressors.Mean())).Fit(x, y, cancellationToken: Token);
        AssertNotSaved("UnknownStep. ", nested);
        AssertHasNoSavedForm(nested.TryGetSavedTrainingData);

        var wrongWidth = new FittedPipeline<MeanRegressionModel>(own.Standardizer, new MeanRegressionModel(2, 1));
        AssertNotSaved("DimensionMismatch. ", wrongWidth);

        // The model has a saved form, so this is true although the save fails.
        Assert.True(wrongWidth.TryGetSavedTrainingData(out var value));
        Assert.Equal(SavedTrainingData.None, value);

        static void AssertNotSaved<T>(string start, FittedPipeline<T> pipeline) where T : IRegressionModel
        {
            using var stream = new MemoryStream();
            var error = Assert.Throws<NotSupportedException>(() => pipeline.Save(stream));
            Assert.StartsWith(start, error.Message, StringComparison.Ordinal);
            Assert.Equal(0, stream.Length);
        }
    }

    [Fact]
    public void SaveAndLoadApplyTheLimits()
    {
        var model = SmallRidge();
        var bytes = Save(model);
        var limits = new SavedFileLimits { MaxFileBytes = bytes.Length - 1 };
        using var stream = new MemoryStream();
        var error = Assert.Throws<NotSupportedException>(() => model.Save(stream, limits));
        Assert.StartsWith("LimitExceeded", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, stream.Length);
        AssertWord("LimitExceeded", () => Pipeline.Load<IRegressionModel>(new MemoryStream(bytes), limits));
        Assert.Throws<ArgumentNullException>(() => model.Save(null!));
        Assert.Throws<ArgumentNullException>(() => Pipeline.Load<IRegressionModel>(null!));
    }

    [Fact]
    public void ACutOrChangedFileFails()
    {
        var bytes = Save(SmallRidge());
        for (var length = 0; length < bytes.Length; length++)
        {
            AssertWord("Truncated", () => Load<IRegressionModel>(bytes[..length]));
        }

        AssertWord("TrailingData", () => Load<IRegressionModel>([.. bytes, 0]));
        for (var i = 0; i < bytes.Length; i++)
        {
            var changed = bytes.ToArray();
            changed[i] ^= 1;
            Assert.Throws<FormatException>(() => Load<IRegressionModel>(changed));
        }
    }

    public static TheoryData<string, string, string, string> ManifestChanges => new()
    {
        { "UnknownFormat", "", "format", "\"axiotypic.posterior\"" },
        { "UnknownVersion", "", "version", "3" },
        { "UnknownField", "", "extra", "1" },
        { "MissingField", "", "elementType", "" },
        { "UnknownType", "", "elementType", "\"float32\"" },
        { "InvalidValue", "", "features", "0" },
        { "DimensionMismatch", "", "features", "2" },
        { "DimensionMismatch", "", "features", "2147483647" },
        { "UnknownStep", "steps/1", "kind", "\"lasso\"" },
        { "UnknownStep", "steps/0", "kind", "\"System.Object, System.Private.CoreLib\"" },
        { "UnsupportedContent", "steps/1", "kind", "\"standardizer\"" },
        { "UnsupportedContent", "steps/0", "kind", "\"mean\"" },
        { "UnknownField", "steps/1", "kind", "\"mean\"" },
        { "UnknownField", "steps/0", "extra", "1" },
        { "InvalidValue", "steps/1", "penalty", "0" },
        { "InvalidValue", "steps/1", "penalty", "1e999" },
        { "InvalidValue", "steps/1", "fastPath", "1" },
        { "MissingField", "steps/1", "interceptResolved", "" },
        { "UnknownField", "steps/1", "mean", "1" },
        { "InvalidReference", "steps/1", "sums", "" },
        { "InvalidReference", "steps/1", "coefficients", "{\"array\":\"other\"}" },
        { "InvalidValue", "steps/1/sums", "observations", "0" },
        { "InvalidValue", "steps/1/sums", "observations", "1.5" },
    };

    [Theory]
    [MemberData(nameof(ManifestChanges))]
    public void AChangedManifestFailsWithItsWord(string word, string path, string field, string json)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(json);
        var (manifest, arrays) = Parts(Save(SmallRidge()));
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
        AssertWord(word, () => Load<IRegressionModel>(bytes));
    }

    [Fact]
    public void AnUnknownStepIsNamedOnlyIfItsNameIsPlain()
    {
        var (manifest, arrays) = Parts(Save(SmallRidge()));
        manifest["content"]!["steps"]![1]!["kind"] = "lasso";
        var error = Assert.Throws<FormatException>(() => Load<IRegressionModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));
        Assert.Contains("'lasso'", error.Message, StringComparison.Ordinal);
        manifest["content"]!["steps"]![1]!["kind"] = "two\nlines";
        error = Assert.Throws<FormatException>(() => Load<IRegressionModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));
        Assert.DoesNotContain("two", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTrainingDataValueMustMatchTheContent()
    {
        var (manifest, arrays) = Parts(Save(SmallRidge()));
        manifest["trainingData"] = "none";
        AssertWord("InvalidValue", () => Load<IRegressionModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));
    }

    [Fact]
    public void AnArrayWithBadValuesFailsWithItsWord()
    {
        // Two proportional columns and an independent one, which is not solved yet: groups [0, 0, 1].
        var (penalty, x, y, queries) = s_ridge["uneven proportional columns"];
        var ridge = WithoutScaling(Regressors.Ridge(penalty).Fit(x, y, cancellationToken: Token));
        var sums = Save(ridge);
        Check<double>(sums, "InvalidValue", "means", values => values[0] = double.NaN);
        Check<double>(sums, "InvalidValue", "scales", values => values[0] = 0);
        Check<double>(sums, "InvalidValue", "coefficients", values => values[0] = double.PositiveInfinity);
        Check<int>(sums, "DimensionMismatch", "sums.groups", values => values[0] = 2);
        Check<int>(sums, "DimensionMismatch", "sums.groups", values => values[0] = -2);
        Check<int>(sums, "InvalidValue", "sums.groups", values => values[2] = 0);
        Check<int>(sums, "InvalidValue", "sums.representatives", values => values[0] = 3);
        Check<int>(sums, "InvalidValue", "sums.representatives", values => values[0] = 0);
        Check<double>(sums, "InvalidValue", "sums.references", values => values[2] = 1);
        Check<double>(sums, "InvalidValue", "sums.references", values => values[0] = 0);
        Check<int>(sums, "LimitExceeded", "sums.exponents", values => values[^1] = int.MaxValue);
        Check<int>(sums, "LimitExceeded", "sums.exponents", values => values[^1] = int.MinValue);
        Check<int>(sums, "InvalidValue", "sums.exponents", values => values[^2] = 1); // The product of the two groups is 0.
        Check<long>(sums, "InvalidValue", "sums.values.starts", values => values[0] = 1);
        Check<long>(sums, "InvalidValue", "sums.values.starts", values => values[2] = values[1]);
        Check<long>(sums, "InvalidValue", "sums.values.starts", values => values[^1] = long.MaxValue);
        Check<long>(sums, "InvalidValue", "sums.values.starts", values => values[1] = long.MinValue);
        Check<byte>(sums, "InvalidValue", "sums.values", values => values[^1] = 2);
        Check<byte>(sums, "InvalidValue", "sums.values", values => values[^1] = 0xFF); // A sum of squares of -1.

        _ = ridge.Predict(queries);
        var solution = Save(ridge);
        Check<int>(solution, "LimitExceeded", "solution.exponents", values => values[1] = int.MaxValue);
        Check<int>(solution, "LimitExceeded", "solution.exponents", values => values[1] = int.MinValue);
        Check<int>(solution, "DimensionMismatch", "solution.denominatorOf", values => values[1] = values.Length);
        Check<int>(solution, "DimensionMismatch", "solution.denominatorOf", values => values[1] = -1);
        Check<byte>(solution, "InvalidValue", "solution.denominators", values => values[0] = 0);
        Check<byte>(solution, "InvalidValue", "solution.denominators", values => values[^1] = 0xFF);

        var leastSquares = Save(WithoutScaling(Regressors.OrdinaryLeastSquares()
            .Fit(Matrix(1, 1, 2, 4), [1, 2, 3], cancellationToken: Token)));
        Check<int>(leastSquares, "LimitExceeded", "exponents", values => values[1] = int.MinValue);
        Check<double>(leastSquares, "InvalidValue", "weights", values => values[1] = double.NaN);

        static void Check<T>(byte[] bytes, string word, string name, Action<T[]> change) where T : unmanaged
        {
            var (manifest, arrays) = Parts(bytes);
            var values = ((SavedArray<T>)arrays[name]).Values.ToArray();
            change(values);
            arrays[name] = Vector(name, values);
            AssertWord(word, () => Load<IRegressionModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));

            // An array of the wrong length or type.
            arrays[name] = Vector(name, new T[values.Length + 1]);
            Assert.Throws<FormatException>(() => Load<IRegressionModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));
            arrays[name] = typeof(T) == typeof(double) ? Vector(name, new int[values.Length])
                : Vector(name, new double[values.Length]);
            AssertWord("UnknownType", () => Load<IRegressionModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));
        }
    }

    [Fact]
    public void SumsThatNoRowsHaveFailWithAWord()
    {
        // Three columns whose products pass every check of a pair, but do not form a positive definite system.
        const double r = -0.75;
        var model = Regressors.Ridge(0.125).Fit(Matrix(3, 1, 0, 0, -1, 0, 0, 0, 1, 0, 0, -1, 0, 0, 0, 1, 0, 0, -1),
            [1, -1, 2, -2, 3, -3], cancellationToken: Token);
        var statistics = Assert.IsType<RidgeStatistics>(model.Coefficients!.TakeSnapshot().Statistics);
        var products = statistics.Products.ToArray().Select(row => row.ToArray()).ToArray();
        foreach (var (i, j) in new[] { (0, 1), (0, 2), (1, 1) })
        {
            products[i][j] = default;
            products[i][j].AddProduct(2, r);
        }

        var changed = new RidgeStatistics(6, 0.125, false, statistics.Groups, statistics.SumY, statistics.Sums,
            statistics.Crosses, products);
        var snapshot = new RidgeCoefficients.Snapshot([0, 1, 2, 3], true, true, null, changed);
        var loaded = Reload(WithoutScaling(new RidgeRegressionModel(new RidgeCoefficients(snapshot), 0.125, false)));
        var query = Matrix(3, 3, -3, 1);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            // An indefinite system can still have a solution. It must not cause any other exception.
            var error = Record.Exception(() => loaded.Predict(query));
            Assert.True(error is null or FormatException or OverflowException, error?.ToString());
        }

        // A singular one has none. The penalty adds 1/8 to 2, and 2 + 1/8 + 2 (−17/16) is 0.
        foreach (var (i, j) in new[] { (0, 1), (0, 2), (1, 1) })
        {
            products[i][j] = default;
            products[i][j].AddProduct(-17, 1.0 / 16);
        }

        loaded = Reload(WithoutScaling(new RidgeRegressionModel(new RidgeCoefficients(snapshot), 0.125, false)));
        AssertWord("InvalidValue", () => loaded.Predict(query));
        AssertWord("InvalidValue", () => loaded.Predict(query));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ChangedNumbersGiveNoOtherException(ulong seed)
    {
        // Change random bytes of the arrays, then add a correct checksum.
        var random = new Philox(seed);
        var files = new List<byte[]>();
        foreach (var (penalty, x, y, queries) in s_ridge.Values)
        {
            var model = WithoutScaling(Regressors.Ridge(penalty, penalizeIntercept: seed % 2 == 0).Fit(x, y, cancellationToken: Token));
            files.Add(Save(model));
            _ = model.Predict(queries);
            files.Add(Save(model));
            files.Add(Save(WithoutScaling(Regressors.Ridge(penalty, penalizeIntercept: seed % 2 == 0)
                .FitWeighted(x, y, [.. y.Select((_, row) => 1.5 + row / 2)], cancellationToken: Token))));
        }

        for (var round = 0; round < 400; round++)
        {
            var bytes = files[round % files.Count].ToArray();
            var start = 8 + (int)BinaryPrimitives.ReadInt64LittleEndian(bytes);
            var changes = 1 + (int)(random.NextDouble() * 3);
            for (var i = 0; i < changes; i++)
            {
                bytes[start + (int)(random.NextDouble() * (bytes.Length - start - 32))] = (byte)(random.NextDouble() * 256);
            }

            SHA256.HashData(bytes.AsSpan(0, bytes.Length - 32), bytes.AsSpan(bytes.Length - 32));
            FittedPipeline<IRegressionModel> loaded;
            try
            {
                loaded = Load<IRegressionModel>(bytes);
            }
            catch (FormatException)
            {
                continue;
            }

            var query = Tensor.Create(Enumerable.Range(0, loaded.FeatureCount).Select(j => j % 2 == 0 ? s_large : -s_large)
                .ToArray(), [1, loaded.FeatureCount]);
            var error = Record.Exception(() => loaded.Predict(query));
            Assert.True(error is null or FormatException or OverflowException, error?.ToString());
        }
    }

    [Fact]
    public void ASolutionWithFarApartExponentsDoesNotMakeAPredictionCostly()
    {
        // The exponents of this file are cheap to write, but half of them add 30 million bit positions to a sum.
        // Valid systems can spread their exponents too, so the prediction must not copy those bits for every term.
        const int features = 1000;
        const int lowest = -30_000 * (features + 1);
        var (bytes, denominators) = SparseSolution(features, j => j % 2 == 0 ? -9 : lowest);
        var loaded = Load<IRegressionModel>(bytes);
        var query = Tensor.Create(Enumerable.Range(0, features).Select(j => j % 3 == 0 ? -1.0 : 1.0).ToArray(), [1, features]);

        // The low terms are far below the last bit of the result.
        var (numerator, denominator) = (BigInteger.Zero, BigInteger.One);
        for (var j = 0; j <= features; j += 2)
        {
            var sign = j > 0 && (j - 1) % 3 == 0 ? -1 : 1;
            numerator = numerator * denominators[j] + sign * denominator;
            denominator *= denominators[j];
        }

        var expected = ExactProductSum.FromFixedPoint(numerator, 9).GetSum(ExactProductSum.FromFixedPoint(denominator, 0));
        var before = GC.GetAllocatedBytesForCurrentThread();
        var actual = loaded.Predict(query);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        AssertSameBits([expected], actual);
        Assert.InRange(allocated, 0, 200_000_000); // Adding one term after another took 6 GB.
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ALongDenominatorOfManyCoefficientsDoesNotMakeAPredictionCostly(int distinct)
    {
        // A file holds each denominator once, however many coefficients share it. The prediction must not make a copy
        // for every coefficient, or look for a common denominator again for every pair of them.
        const int features = 399;
        const int bits = 160_000;
        var random = new Philox(5);
        var denominators = new BigInteger[distinct];
        for (var i = 0; i < distinct; i++)
        {
            var digits = new byte[bits / 8];
            for (var j = 0; j < digits.Length; j++)
            {
                digits[j] = (byte)(random.NextDouble() * 256);
            }

            (digits[0], digits[^1]) = ((byte)(digits[0] | 1), 0x7F);
            denominators[i] = new BigInteger(digits);
        }

        var solution = new (ExactProductSum Numerator, ExactProductSum Denominator)[features + 1];
        for (var j = 0; j <= features; j++)
        {
            solution[j] = (ExactProductSum.FromFixedPoint(1, -bits), ExactProductSum.FromFixedPoint(denominators[j % distinct], 0));
        }

        var loaded = Load<IRegressionModel>(SaveSolution(solution));
        var query = Matrix(features, [.. Enumerable.Repeat(1.0, features)]);

        // Every denominator belongs to the same number of coefficients.
        var product = denominators.Aggregate(BigInteger.One, (total, value) => total * value);
        var numerator = denominators.Aggregate(BigInteger.Zero, (total, value) => total + product / value) * (solution.Length / distinct);
        var expected = ExactProductSum.FromFixedPoint(numerator, -bits).GetSum(ExactProductSum.FromFixedPoint(product, 0));
        var before = GC.GetAllocatedBytesForCurrentThread();
        var actual = loaded.Predict(query);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        AssertSameBits([expected], actual);
        Assert.InRange(allocated, 0, 2_000_000);
    }

    [Fact]
    public void ASolutionTooLargeForACoefficientFails()
    {
        // 2^1023 and 2^1025 / 3 round to a finite double. 2^1024 / 1 and 2^1026 / 3 do not.
        _ = Load<IRegressionModel>(SparseSolution(2, j => j == 0 ? 1023 : 1025).Bytes);
        foreach (var (index, exponent) in new[] { (0, 1024), (0, 1025), (1, 1026), (1, 1027) })
        {
            AssertWord("LimitExceeded", () => Load<IRegressionModel>(SparseSolution(2, j => j == index ? exponent : 0).Bytes));
        }

        // The midpoint above the largest double, (2^54 - 1) 2^970, rounds to infinity. Anything below it does not.
        var midpoint = (BigInteger.One << 54) - 1;
        BigInteger[] denominators = [1, 3, (BigInteger.One << 200) + 1];
        foreach (var denominator in denominators)
        {
            foreach (var sign in new[] { -1, 1 })
            {
                var bound = sign * midpoint * denominator;
                AssertWord("LimitExceeded", () => Load<IRegressionModel>(File(bound, 970, denominator)));

                // One unit less, and a smaller unit.
                var below = (bound << 60) - sign;
                Assert.Equal(sign * double.MaxValue, Load<RidgeRegressionModel>(File(below, 910, denominator)).Predict(Matrix(1, 0))[0]);
                var above = (bound << 60) + sign;
                AssertWord("LimitExceeded", () => Load<IRegressionModel>(File(above, 910, denominator)));
            }
        }

        static byte[] File(BigInteger numerator, int exponent, BigInteger denominator) => SaveSolution(
        [
            (ExactProductSum.FromFixedPoint(numerator, -exponent), ExactProductSum.FromFixedPoint(denominator, 0)),
            (default, ExactProductSum.FromFixedPoint(1, 0)),
        ]);
    }

    [Fact]
    public void ExactPredictionsShareOneWorkspace()
    {
        // Every slope is zero, so each row needs the exact sum but has no term to add.
        const int features = 3000;
        const int rows = 128;
        var x = new double[2 * features];
        x.AsSpan(0, features).Fill(-1);
        x.AsSpan(features).Fill(1);
        var model = Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(1))
            .Fit(Tensor.Create(x, [2, features]), [0, 0], cancellationToken: Token);
        var query = new double[rows * features];
        query.AsSpan().Fill(1);
        var queries = Tensor.Create(query, [rows, features]);
        var predictions = new double[rows];
        model.Model.PredictInto(queries, predictions);
        var before = GC.GetAllocatedBytesForCurrentThread();
        model.Model.PredictInto(queries, predictions);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.All(predictions, value => Assert.Equal(0, value));
        Assert.InRange(allocated, 0, 1_000_000); // One workspace for each row took 17 MB.
    }

    [Fact]
    public void AnUnknownStepAfterTheOthersIsNamed()
    {
        var (manifest, arrays) = Parts(Save(SmallRidge()));
        var steps = manifest["content"]!["steps"]!.AsArray();
        steps.Add(new JsonObject { ["kind"] = "mean" });
        AssertWord("UnsupportedContent", () => Load<IRegressionModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));
        steps.Add(new JsonObject { ["kind"] = "lasso" });
        AssertWord("UnknownStep", () => Load<IRegressionModel>(Raw(manifest.ToJsonString(), [.. arrays.Values])));
    }

    // Coefficient j has the exact value 2^exponent / (2j + 1).
    private static (byte[] Bytes, int[] Denominators) SparseSolution(int features, Func<int, int> exponent)
    {
        var solution = new (ExactProductSum Numerator, ExactProductSum Denominator)[features + 1];
        var denominators = new int[features + 1];
        for (var j = 0; j <= features; j++)
        {
            denominators[j] = 2 * j + 1;
            solution[j] = (ExactProductSum.FromFixedPoint(1, -exponent(j)), ExactProductSum.FromFixedPoint(denominators[j], 0));
        }

        return (SaveSolution(solution), denominators);
    }

    private static byte[] SaveSolution((ExactProductSum Numerator, ExactProductSum Denominator)[] solution)
    {
        var snapshot = new RidgeCoefficients.Snapshot(new double[solution.Length], FastPath: false, InterceptResolved: false,
            solution, Statistics: null);
        return Save(WithoutScaling(new RidgeRegressionModel(new RidgeCoefficients(snapshot), 1, true)));
    }

    private static void CheckRidge(FittedPipeline<RidgeRegressionModel> pipeline, Tensor<double> queries)
    {
        Assert.Equal(SavedTrainingData.Derived, pipeline.TrainingData);
        var before = Save(pipeline);
        var second = Reload(Load<RidgeRegressionModel>(before));
        var expected = pipeline.Predict(queries);
        AssertSameBits(expected, Load<RidgeRegressionModel>(before).Predict(queries));
        AssertSameBits(expected, second.Predict(queries));

        // One query at a time, because the first one can solve for those after it.
        for (var row = 0; row < expected.Length; row++)
        {
            var width = pipeline.FeatureCount;
            var query = Tensor.Create(Enumerable.Range(0, width).Select(j => queries[row, j]).ToArray(), [1, width]);
            AssertSameBits([expected[row]], Load<RidgeRegressionModel>(before).Predict(query));
        }

        // The original has solved what the queries need, so its file can hold another state.
        var after = Load<RidgeRegressionModel>(Save(pipeline));
        AssertSameBits(expected, after.Predict(queries));
        AssertSameBits(pipeline.Model.Slopes.ToArray(), after.Model.Slopes.ToArray());
        AssertSameBits([pipeline.Model.Intercept], [after.Model.Intercept]);
        Assert.Equal(State(pipeline.Model), State(after.Model));
    }

    private static (bool Solution, bool Sums) State(RidgeRegressionModel model)
    {
        var snapshot = model.Coefficients!.TakeSnapshot();
        return (snapshot.Solution is not null, snapshot.Statistics is not null);
    }

    private static FittedPipeline<RidgeRegressionModel> SmallRidge() =>
        Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(3))
            .Fit(Matrix(1, -1, 0, 1), [1, 4, 4], cancellationToken: Token);

    // Means of 0 and scales of 1 pass each query to the model unchanged.
    private static FittedPipeline<TModel> WithoutScaling<TModel>(TModel model) where TModel : IRegressionModel
    {
        var ones = new double[model.FeatureCount];
        Array.Fill(ones, 1);
        return new(new FittedStandardizer(new double[model.FeatureCount], ones, null, null), model);
    }

    private static Tensor<double> Matrix(int columns, params double[] values) =>
        Tensor.Create(values, [values.Length / columns, columns]);

    private static string VersionOne(string content) =>
        content.Replace("\"version\":2", "\"version\":1", StringComparison.Ordinal);

    private static byte[] Save<TModel>(FittedPipeline<TModel> pipeline) where TModel : IRegressionModel
    {
        using var stream = new MemoryStream();
        pipeline.Save(stream);
        return stream.ToArray();
    }

    private static FittedPipeline<TModel> Load<TModel>(byte[] bytes) where TModel : IRegressionModel
    {
        using var stream = new MemoryStream(bytes, writable: false);
        return Pipeline.Load<TModel>(stream);
    }

    private static FittedPipeline<TModel> Reload<TModel>(FittedPipeline<TModel> pipeline) where TModel : IRegressionModel
    {
        var bytes = Save(pipeline);
        var loaded = Load<TModel>(bytes);
        Assert.Equal(bytes, Save(loaded));
        return loaded;
    }

    private static void AssertSamePredictions<TModel>(FittedPipeline<TModel> expected, FittedPipeline<TModel> actual,
        Tensor<double> queries) where TModel : IRegressionModel =>
        AssertSameBits(expected.Predict(queries), actual.Predict(queries));

    private sealed class OwnRegressor : IRegressor<OwnModel>
    {
        public OwnModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default) => new((int)features.Lengths[1]);
    }

    private sealed class OwnModel(int featureCount) : RegressionModel(featureCount)
    {
        protected override void PredictCore(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
            destination.Clear();
    }
}
