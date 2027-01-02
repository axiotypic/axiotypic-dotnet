// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Microsoft.ML.OnnxRuntime;

namespace Axiotypic.MachineLearning.Onnx;

public sealed class OnnxExporterTests
{
    private static readonly double s_offset = Math.ScaleB(1, 53);

    public static TheoryData<OnnxPrecision> Precisions => [OnnxPrecision.Double, OnnxPrecision.Single];

    [Theory]
    [InlineData(OnnxPrecision.Double, 1, false)]
    [InlineData(OnnxPrecision.Double, 1, true)]
    [InlineData(OnnxPrecision.Double, 5, false)]
    [InlineData(OnnxPrecision.Double, 10_000, false)]
    [InlineData(OnnxPrecision.Double, 10_000, true)]
    [InlineData(OnnxPrecision.Single, 1, false)]
    [InlineData(OnnxPrecision.Single, 1, true)]
    [InlineData(OnnxPrecision.Single, 5, false)]
    [InlineData(OnnxPrecision.Single, 10_000, false)]
    [InlineData(OnnxPrecision.Single, 10_000, true)]
    public void OneRowAndManyRowsAgree(OnnxPrecision precision, int count, bool penalizeIntercept)
    {
        double[] centers = [0, 40, -7, 1000];
        double[] scales = [1, 5, 0.01, 30];
        Example.Check(Example.Fit(Example.Rows(40, centers, scales), Targets(40), 0.5, penalizeIntercept),
            Example.Rows(count, centers, scales, seed: 1), precision);
    }

    [Theory]
    [MemberData(nameof(Precisions))]
    public void OneFeatureAndNoRowsAgree(OnnxPrecision precision)
    {
        var pipeline = Example.Fit(Example.Matrix(1, -1, 0, 1), [1, 4, 4], penalty: 3);
        Example.Check(pipeline, Example.Matrix(1, 2, 0.1), precision);
        using var graph = new OnnxGraph(OnnxExporter.Export(pipeline, precision));
        Assert.Empty(graph.Run(Tensor.Create<double>([], [0, 1]), precision));
    }

    [Theory]
    [InlineData(OnnxPrecision.Double, false)]
    [InlineData(OnnxPrecision.Double, true)]
    [InlineData(OnnxPrecision.Single, false)]
    [InlineData(OnnxPrecision.Single, true)]
    public void ConstantColumnsAgree(OnnxPrecision precision, bool penalizeIntercept)
    {
        // The new rows differ from the constants, which 0.1 and 1e7 / 3 make inexact in single precision.
        double[] centers = [0.1, 2, 1e7 / 3];
        var some = Example.Fit(Example.Rows(20, centers, [0, 1, 0]), Targets(20), 0.5, penalizeIntercept);
        Example.Check(some, Example.Rows(50, centers, [1, 1, 1], seed: 1), precision);

        // The model then has no slopes, and predicts the mean unless the penalty includes the intercept.
        var all = Example.Fit(Example.Rows(20, centers, [0, 0, 0]), Targets(20), 0.5, penalizeIntercept);
        Example.Check(all, Example.Rows(50, centers, [1, 1, 1], seed: 1), precision);
    }

    // Extreme here means close to a limit of the number format: a mean 2^53 (or 2^24) times its scale, scales and
    // targets near the ends of the range, and rows very many scales from the mean. The terms of a prediction still do
    // not cancel, because only one column varies far from its mean, so the limits of the plan apply.
    [Theory]
    [InlineData("offset")]
    [InlineData("large scale")]
    [InlineData("small scale")]
    [InlineData("subnormal scale")]
    [InlineData("large targets")]
    [InlineData("small targets")]
    [InlineData("far rows")]
    public void ExtremeValuesAgreeInDoublePrecision(string name)
    {
        var (center, scale, target, distance) = name switch
        {
            "offset" => (s_offset, 4, 1, 1),
            "large scale" => (0, 1e307, 1, 1),
            "small scale" => (0, 1e-307, 1, 1),
            "subnormal scale" => (0, 100 * double.Epsilon, 1, 1),
            "large targets" => (0, 1, 1e300, 1),
            "small targets" => (0, 1, 1e-300, 1),
            _ => (0.0, 1.0, 1.0, 1e150),
        };
        CheckExtreme(center, scale, target, distance, OnnxPrecision.Double);
    }

    [Theory]
    [InlineData("offset")]
    [InlineData("large scale")]
    [InlineData("small scale")]
    [InlineData("large targets")]
    [InlineData("small targets")]
    [InlineData("far rows")]
    public void ExtremeValuesAgreeInSinglePrecision(string name)
    {
        var (center, scale, target, distance) = name switch
        {
            "offset" => (16_777_216, 4, 1, 1),
            "large scale" => (0, 1e37, 1, 1),
            "small scale" => (0, 1e-36, 1, 1),
            "large targets" => (0, 1, 1e36, 1),
            "small targets" => (0, 1, 1e-36, 1),
            _ => (0.0, 1.0, 1.0, 1e18),
        };
        CheckExtreme(center, scale, target, distance, OnnxPrecision.Single);
    }

    [Theory]
    [MemberData(nameof(Precisions))]
    public void ALargeMeanKeepsWhatRoundingRemoves(OnnxPrecision precision)
    {
        // The mean lies halfway between two neighbors, so one number cannot hold it.
        var low = precision == OnnxPrecision.Double ? s_offset : 16_777_216;
        var x = Example.Matrix(1, low, low + 2, low, low + 2);
        var pipeline = Example.Fit(x, [1, 3, 1, 3], penalty: 4);
        Assert.Equal([1.5, 2.5, 1.5, 2.5], pipeline.Predict(x));
        Example.Check(pipeline, x, precision);
    }

    [Theory]
    [MemberData(nameof(Precisions))]
    public void TheStandardizedValuesAgree(OnnxPrecision precision)
    {
        double[] centers = [3, 5000, -0.25];
        double[] scales = [2, 9, 0.001];
        var pipeline = Example.Fit(Example.Rows(30, centers, scales), Targets(30));

        // Protobuf merges a message that occurs twice, so appending a graph with one more output adds that output.
        var output = new ProtobufMessage().Add(12, OnnxModel.Matrix("standardized", 3, precision));
        byte[] model = [.. OnnxExporter.Export(pipeline, precision), .. new ProtobufMessage().Add(7, output).ToArray()];
        var rows = Example.Narrow(Example.Rows(9, centers, scales, seed: 1), precision);
        var expected = new double[27];
        pipeline.Standardizer.TransformInto(rows, expected);
        using var graph = new OnnxGraph(model);
        Example.CheckClose(expected, graph.Run(rows, precision, "standardized"), precision);
    }

    [Theory]
    [InlineData(OnnxPrecision.Double, typeof(double))]
    [InlineData(OnnxPrecision.Single, typeof(float))]
    public void TheGraphDeclaresItsNamesTypesAndShapes(OnnxPrecision precision, Type type)
    {
        var pipeline = Example.Fit(Example.Matrix(2, 1, 9, 2, 7, 4, 8), [1, 2, 4]);
        using var graph = new OnnxGraph(OnnxExporter.Export(pipeline, precision));
        var input = Assert.Single(graph.Session.InputMetadata);
        var output = Assert.Single(graph.Session.OutputMetadata);
        Assert.Equal(("features", type), (input.Key, input.Value.ElementType));
        Assert.Equal(("predictions", type), (output.Key, output.Value.ElementType));
        Assert.Equal([-1, 2], input.Value.Dimensions);
        Assert.Equal([-1, 1], output.Value.Dimensions);
        Assert.Equal(["N", ""], input.Value.SymbolicDimensions);
        Assert.Equal(["N", ""], output.Value.SymbolicDimensions);

        // The graph fixes the number of features, as the pipeline does.
        Assert.Throws<OnnxRuntimeException>(() => graph.Run(Example.Matrix(3, 1, 2, 3), precision));
    }

    [Fact]
    public void TermsThatCancelLeaveTheGraphWithinItsRoundingError()
    {
        // The slopes are 2 and 2/3, so the terms of the first row cancel. The pipeline then solves again and predicts
        // exactly 1. The graph has only the rounded slopes.
        double[] x = [-1, -1, -1, 1, 1, -1, 1, 1, -1, -1, -1, 1, 1, -1, 1, 1];
        var pipeline = Example.Fit(Example.Matrix(2, x), [-3, -1, 3, 5, -3, -1, 3, 5], penalty: 4);
        foreach (var size in (double[])[Math.ScaleB(1, 20), Math.ScaleB(1, 100)])
        {
            var rows = Example.Matrix(2, size, -3 * size);
            Assert.Equal([1], pipeline.Predict(rows));
            using var graph = new OnnxGraph(OnnxExporter.Export(pipeline));
            var error = Math.Abs(graph.Run(rows, OnnxPrecision.Double)[0] - 1);
            TestContext.Current.TestOutputHelper?.WriteLine($"Terms of {2 * size:E1}: error {error:E2}");

            // Each of the two features, the intercept and the slopes adds at most about one unit of rounding. The errors
            // can also cancel. On Arm64 the products of the smaller terms round to 2^21 and -2^21, and the error is 0.
            Assert.InRange(error, 0, 5 * Math.ScaleB(4 * size, -53));
        }
    }

    [Fact]
    public void ASlopeTooSmallForADoubleIsZeroInTheGraph()
    {
        // The slope is a third of the smallest double. The pipeline keeps the fraction.
        var pipeline = Example.Fit(Example.Matrix(1, -1, 1), [-double.Epsilon, double.Epsilon], penalty: 4);
        var rows = Example.Matrix(1, Math.ScaleB(1, 1023));
        Assert.Equal([0], pipeline.Model.Slopes.ToArray());
        Assert.Equal(Math.ScaleB(1, -51) / 3, pipeline.Predict(rows)[0], 1e-30);
        using var graph = new OnnxGraph(OnnxExporter.Export(pipeline));
        Assert.Equal([0], graph.Run(rows, OnnxPrecision.Double));
    }

    [Fact]
    public void TheGraphGivesAnInfinityOrNaNWhereThePipelineThrowsOrAvoidsAnOverflow()
    {
        var steep = Example.Fit(Example.Matrix(1, -1, 1), [-10, 10], penalty: 0.1);
        using var graph = new OnnxGraph(OnnxExporter.Export(steep));
        var large = Example.Matrix(1, double.MaxValue);
        Assert.Throws<OverflowException>(() => steep.Predict(large));
        Assert.Equal([double.PositiveInfinity], graph.Run(large, OnnxPrecision.Double));
        Assert.Throws<ArgumentException>(() => steep.Predict(Example.Matrix(1, double.NaN)));
        Assert.Equal([double.NaN], graph.Run(Example.Matrix(1, double.NaN), OnnxPrecision.Double));

        // Subtracting the mean overflows. The pipeline then halves both numbers first, which the graph does not.
        var wide = Example.Fit(Example.Matrix(1, -double.MaxValue, 0), [1, 2]);
        using var wideGraph = new OnnxGraph(OnnxExporter.Export(wide));
        Assert.Equal(2.7, wide.Predict(large)[0], 1e-12);
        Assert.Equal([double.PositiveInfinity], wideGraph.Run(large, OnnxPrecision.Double));
    }

    [Fact]
    public void ASinglePrecisionInputCanLoseTheDifferencesBetweenRows()
    {
        // These rows differ, but all of them round to one float. The graph cannot get back what the caller rounded.
        var x = Example.Matrix(1, 1e9, 1e9 + 8, 1e9, 1e9 + 8);
        var pipeline = Example.Fit(x, [1, 3, 1, 3], penalty: 4);
        Assert.Equal([1.5, 2.5, 1.5, 2.5], pipeline.Predict(x));
        using var graph = new OnnxGraph(OnnxExporter.Export(pipeline, OnnxPrecision.Single));
        Example.CheckClose([1.5, 1.5, 1.5, 1.5], graph.Run(x, OnnxPrecision.Single), OnnxPrecision.Single);
    }

    [Fact]
    public void ASinglePrecisionGraphCanLoseTheLastDigitsOfASmallMean()
    {
        // The mean is 2^-139 + 2^-151. The first part is a float, but the second rounds to zero.
        var (mean, scale) = (Math.ScaleB(1, -139), Math.ScaleB(1, -124));
        var x = Example.Matrix(1, mean - scale, mean + scale + Math.ScaleB(1, -150));
        var pipeline = Example.Fit(x, [-1e10, 1e10], penalty: 2);
        var rows = Example.Matrix(1, mean);
        Assert.Equal(-37.25, pipeline.Predict(rows)[0], 0.01);
        using var graph = new OnnxGraph(OnnxExporter.Export(pipeline, OnnxPrecision.Single));
        Assert.Equal([0], graph.Run(rows, OnnxPrecision.Single));
    }

    [Fact]
    public void AStepWithoutAGraphIsNamed()
    {
        var start = Pipeline.Start(Transforms.Standardize());
        var ridge = Regressors.Ridge(1);
        CheckRefused(Regressors.Mean(), "'MeanRegressionModel'");
        CheckRefused(Regressors.OrdinaryLeastSquares(), "'OrdinaryLeastSquaresRegressionModel'");
        CheckRefused(start.Then(ridge), "'FittedPipeline`1'");
        const string columns = "'RidgeRegressionModel' takes 1 features, but the step before it gives 2";
        CheckRefused(new OtherColumns(), columns);
        var typed = Fit(new OtherColumns());
        CheckError(precision => OnnxExporter.Export(typed, precision), columns);

        // The type of a loaded pipeline does not say which model the file held.
        var loaded = Example.ReloadAny(Fit(Regressors.OrdinaryLeastSquares()));
        CheckError(precision => OnnxExporter.Export(loaded, precision), "'OrdinaryLeastSquaresRegressionModel'");

        FittedPipeline<TModel> Fit<TModel>(IRegressor<TModel> regressor) where TModel : IRegressionModel =>
            start.Then(regressor).Fit(Example.Matrix(2, 1, 2, 3, 5, 4, 9, 6, 1), [1, 2, 3, 5],
                cancellationToken: TestContext.Current.CancellationToken);

        void CheckRefused(IRegressor<IRegressionModel> regressor, string message)
        {
            var pipeline = Fit(regressor);
            CheckError(precision => OnnxExporter.Export(pipeline, precision), message);
        }

        static void CheckError(Func<OnnxPrecision, byte[]> export, string message)
        {
            foreach (var precision in Enum.GetValues<OnnxPrecision>())
            {
                var error = Assert.Throws<NotSupportedException>(() => export(precision));
                Assert.Contains(message, error.Message, StringComparison.Ordinal);
                Assert.EndsWith("Nothing was exported.", error.Message, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void OnlyARidgeOrAnInterfaceTypedPipelineCompiles()
    {
        // FittedPipeline<TModel> is a class, so it converts to neither parameter type unless it is that type.
        var parameters = typeof(OnnxExporter).GetMethods().Where(method => method.Name == nameof(OnnxExporter.Export))
            .Select(method => method.GetParameters()[0].ParameterType);
        Assert.Equivalent(new[] { typeof(FittedPipeline<RidgeRegressionModel>), typeof(FittedPipeline<IRegressionModel>) },
            parameters, strict: true);
    }

    [Fact]
    public void BothPathsTakePositionalNamedAndDefaultArguments()
    {
        var typed = Example.Fit(Example.Matrix(1, -1, 0, 1), [1, 4, 4], penalty: 3);
        var any = Example.ReloadAny(typed);
        var (wide, narrow) = (OnnxExporter.Export(typed, OnnxPrecision.Double), OnnxExporter.Export(typed, OnnxPrecision.Single));
        Assert.NotEqual(wide, narrow);
        Assert.Equal(wide, OnnxExporter.Export(typed));
        Assert.Equal(wide, OnnxExporter.Export(any));
        Assert.Equal(wide, OnnxExporter.Export(pipeline: any));
        Assert.Equal(narrow, OnnxExporter.Export(typed, precision: OnnxPrecision.Single));
        Assert.Equal(narrow, OnnxExporter.Export(any, precision: OnnxPrecision.Single));
        Assert.Equal(narrow, OnnxExporter.Export(precision: OnnxPrecision.Single, pipeline: typed));
        Assert.Equal(narrow, OnnxExporter.Export(precision: OnnxPrecision.Single, pipeline: any));
    }

    [Theory]
    [InlineData(1, 1e-50, 1, "'FittedStandardizer' in single precision, because its scale at position 1")]
    [InlineData(1, 1e-39, 1, "'FittedStandardizer' in single precision, because its scale at position 1")]
    [InlineData(1, double.Epsilon, 1, "'FittedStandardizer' in single precision, because its scale at position 1")]
    [InlineData(1, 1e40, 1, "'FittedStandardizer' in single precision, because its scale at position 1")]
    [InlineData(1e40, 1e30, 1, "'FittedStandardizer' in single precision, because its mean at position 1")]
    [InlineData(1, 1, 1e40, "'RidgeRegressionModel' in single precision, because its slope at position 0")]
    public void AConstantOutsideTheRangeOfSinglePrecisionIsNamed(double center, double scale, double target,
        string message)
    {
        // A scale this small would vanish beside a center of 1.
        center = scale < 1e-10 ? 0 : center;
        var x = Example.Matrix(2, -1, center - (4 * scale), 1, center + (4 * scale), -1, center + (4 * scale), 1,
            center - (4 * scale));
        var pipeline = Example.Fit(x, [-3 * target, 2 * target, -target, 4 * target]);
        var error = Assert.Throws<NotSupportedException>(() => OnnxExporter.Export(pipeline, OnnxPrecision.Single));
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
        Assert.EndsWith("Nothing was exported.", error.Message, StringComparison.Ordinal);
        var any = Example.ReloadAny(pipeline);
        Assert.Equal(error.Message,
            Assert.Throws<NotSupportedException>(() => OnnxExporter.Export(any, OnnxPrecision.Single)).Message);
        Example.Check(pipeline, x, OnnxPrecision.Double);
    }

    [Fact]
    public void ALoadedMeanCorrectionMustStayFiniteInTheGraph()
    {
        var model = Example.Fit(Example.Matrix(1, -1, 1), [-1, 1]).Model;
        var pipeline = Example.Reload(new FittedPipeline<RidgeRegressionModel>(
            new FittedStandardizer([0], [1], [1e40], null), model));

        var error = Assert.Throws<NotSupportedException>(() => OnnxExporter.Export(pipeline, OnnxPrecision.Single));
        Assert.Contains("mean correction at position 0", error.Message, StringComparison.Ordinal);
        Example.Check(pipeline, Example.Matrix(1, 0), OnnxPrecision.Double);
    }

    [Fact]
    public void AnInterceptOutsideTheRangeOfSinglePrecisionIsNamed()
    {
        var pipeline = Example.Fit(Example.Matrix(1, 1, 1), [1e40, 1e40]);
        var error = Assert.Throws<NotSupportedException>(() => OnnxExporter.Export(pipeline, OnnxPrecision.Single));
        Assert.Contains("'RidgeRegressionModel' in single precision, because its intercept", error.Message,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("mean", "'FittedStandardizer' in single precision, because its mean at position 0")]
    [InlineData("slope", "'RidgeRegressionModel' in single precision, because its slope at position 0")]
    [InlineData("intercept", "'RidgeRegressionModel' in single precision, because its intercept at position 0")]
    public void AConstantThatSinglePrecisionRoundsToZeroIsNamed(string constant, string message)
    {
        // The mean is 2^-151. For the slope the targets have a mean of zero, and for the intercept the slope is zero.
        var a = Math.ScaleB(1, -124);
        var pipeline = constant switch
        {
            "mean" => Example.Fit(Example.Matrix(1, -a, a + Math.ScaleB(1, -150)), [-1e10, 1e10], penalty: 2),
            "slope" => Example.Fit(Example.Matrix(1, -1, 1), [-1e-50, 1e-50]),
            _ => Example.Fit(Example.Matrix(1, -1, 1), [1e-50, 1e-50]),
        };
        var error = Assert.Throws<NotSupportedException>(() => OnnxExporter.Export(pipeline, OnnxPrecision.Single));
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
        Assert.EndsWith("Nothing was exported.", error.Message, StringComparison.Ordinal);
        Example.Check(pipeline, Example.Matrix(1, 0, a), OnnxPrecision.Double);
    }

    // The graph divides by the reciprocal of a multiplier. Fitting uses only 1 and 2^96, but a file can hold others.
    [Theory]
    [InlineData(OnnxPrecision.Double, 1, -1024, false)]
    [InlineData(OnnxPrecision.Double, 1, -1023, true)]
    [InlineData(OnnxPrecision.Double, 1, 1023, true)]
    [InlineData(OnnxPrecision.Single, 1, -128, false)]
    [InlineData(OnnxPrecision.Single, 1, -127, true)]
    [InlineData(OnnxPrecision.Single, 1, 149, true)]
    [InlineData(OnnxPrecision.Single, 1, 150, false)]
    [InlineData(OnnxPrecision.Single, 1.5, 148, false)]
    public void AMultiplierNeedsAReciprocalInTheGraph(OnnxPrecision precision, double significand, int exponent,
        bool isAccepted)
    {
        var model = Example.Fit(Example.Matrix(2, -1, -1, 1, -1, -1, 1, 1, 1), [1, 2, 3, 5]).Model;
        var multiplier = Math.ScaleB(significand, exponent);

        // The second feature is 4 / multiplier or the largest power of two, and its standardized value is 1.
        var feature = Math.ScaleB(1, Math.Min(2 - exponent, precision == OnnxPrecision.Double ? 1023 : 127));
        var pipeline = Example.Reload(new FittedPipeline<RidgeRegressionModel>(
            new FittedStandardizer([0, 0], [1, feature * multiplier], null, [1, multiplier]), model));
        var rows = Example.Matrix(2, 0.5, feature);
        Assert.Equal(model.Predict(Example.Matrix(2, 0.5, 1)), pipeline.Predict(rows));
        if (isAccepted)
        {
            Example.Check(pipeline, rows, precision);
            return;
        }

        var error = Assert.Throws<NotSupportedException>(() => OnnxExporter.Export(pipeline, precision));
        Assert.Contains($"'FittedStandardizer' in {(precision == OnnxPrecision.Double ? "double" : "single")} precision, " +
            "because its multiplier at position 1", error.Message, StringComparison.Ordinal);
        Assert.EndsWith("Nothing was exported.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ExportChecksItsArguments()
    {
        var pipeline = Example.Fit(Example.Matrix(1, 1, 2), [1, 2]);
        var any = Example.ReloadAny(pipeline);
        Assert.Throws<ArgumentNullException>("pipeline",
            () => OnnxExporter.Export((FittedPipeline<RidgeRegressionModel>)null!));
        Assert.Throws<ArgumentNullException>("pipeline",
            () => OnnxExporter.Export((FittedPipeline<IRegressionModel>)null!));
        Assert.Throws<ArgumentOutOfRangeException>("precision", () => OnnxExporter.Export(pipeline, (OnnxPrecision)2));
        Assert.Throws<ArgumentOutOfRangeException>("precision", () => OnnxExporter.Export(any, (OnnxPrecision)2));
    }

    private static double[] Targets(int count, double scale = 1)
    {
        var targets = new double[count];
        for (var i = 0; i < count; i++)
        {
            targets[i] = scale * (10 + (i % 7) - (0.3 * (i % 4)));
        }

        return targets;
    }

    private static void CheckExtreme(double center, double scale, double target, double distance,
        OnnxPrecision precision)
    {
        // The second column is ordinary.
        double[] centers = [center, 3];
        var pipeline = Example.Fit(Example.Rows(40, centers, [scale, 1]), Targets(40, target));
        Example.Check(pipeline, Example.Rows(200, centers, [scale * distance, 1], seed: 1), precision,
            Math.Min(target, 1));
    }

    // Returns a ridge model that it fitted to the first column alone.
    private sealed class OtherColumns : IRegressor<RidgeRegressionModel>
    {
        public RidgeRegressionModel Fit(Tensor<double> features, double[] targets, FitOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var first = new double[targets.Length];
            for (var i = 0; i < first.Length; i++)
            {
                first[i] = features[i, 0];
            }

            return Regressors.Ridge(1).Fit(Example.Matrix(1, first), targets, options, cancellationToken);
        }
    }
}
