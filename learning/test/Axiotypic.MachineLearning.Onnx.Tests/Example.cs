// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning.Onnx;

/// <summary>Fits pipelines and compares the three ways to predict with them.</summary>
internal static class Example
{
    /// <summary>The limit from the plan, both absolute and relative to the prediction.</summary>
    public static double Limit(OnnxPrecision precision) => precision == OnnxPrecision.Double ? 1e-12 : 1e-5;

    public static Tensor<double> Matrix(int columns, params double[] values) =>
        Tensor.Create(values, [values.Length / columns, columns]);

    /// <summary>Makes repeatable rows, with values between -1 and 1 before each column gets its center and scale.</summary>
    public static Tensor<double> Rows(int count, double[] centers, double[] scales, int seed = 0)
    {
        var values = new double[count * centers.Length];
        for (var i = 0; i < values.Length; i++)
        {
            // The multiples of an irrational number spread evenly, and give the same bits on every machine.
            var fraction = (i + 1 + (1000.0 * seed)) * 0.6180339887498949 % 1;
            var column = i % centers.Length;
            values[i] = centers[column] + (scales[column] * ((2 * fraction) - 1));
        }

        return Matrix(centers.Length, values);
    }

    public static FittedPipeline<RidgeRegressionModel> Fit(Tensor<double> x, double[] y, double penalty = 0.5,
        bool penalizeIntercept = false) =>
        Pipeline.Start(Transforms.Standardize()).Then(Regressors.Ridge(penalty, penalizeIntercept))
            .Fit(x, y, cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>Saves the pipeline and loads it again.</summary>
    public static FittedPipeline<RidgeRegressionModel> Reload(FittedPipeline<RidgeRegressionModel> pipeline)
    {
        using var file = Save(pipeline);
        return Pipeline.Load<RidgeRegressionModel>(file);
    }

    /// <summary>Saves the pipeline and loads it again as one whose model is known only through an interface.</summary>
    public static FittedPipeline<IRegressionModel> ReloadAny<TModel>(FittedPipeline<TModel> pipeline)
        where TModel : IRegressionModel
    {
        using var file = Save(pipeline);
        return Pipeline.Load<IRegressionModel>(file);
    }

    /// <summary>Gives the rows that a graph sees. In single precision, rounding the input is up to the caller.</summary>
    public static Tensor<double> Narrow(Tensor<double> rows, OnnxPrecision precision)
    {
        var values = new double[rows.FlattenedLength];
        rows.FlattenTo(values);
        return precision == OnnxPrecision.Double
            ? rows
            : Tensor.Create(Array.ConvertAll(values, value => (double)(float)value), rows.Lengths);
    }

    /// <summary>Checks that the pipeline, its reloaded copies and the graph agree within the limit of the plan.</summary>
    /// <remarks>Set <c>unit</c> to the size of small targets, because the absolute part of the limit would otherwise
    /// accept any small prediction.</remarks>
    public static void Check(FittedPipeline<RidgeRegressionModel> pipeline, Tensor<double> rows, OnnxPrecision precision,
        double unit = 1)
    {
        // Save first, because a prediction can change the state that the file holds.
        var loaded = Reload(pipeline);
        var loadedAny = ReloadAny(pipeline);
        rows = Narrow(rows, precision);
        var expected = pipeline.Predict(rows);
        Assert.Equal(expected, loaded.Predict(rows));
        var model = OnnxExporter.Export(pipeline, precision);
        Assert.Equal(model, OnnxExporter.Export(loaded, precision));
        Assert.Equal(model, OnnxExporter.Export(loadedAny, precision));
        foreach (var optimize in (bool[])[true, false])
        {
            using var graph = new OnnxGraph(model, optimize);
            CheckClose(expected, graph.Run(rows, precision), precision, unit);
        }
    }

    public static void CheckClose(double[] expected, double[] actual, OnnxPrecision precision, double unit = 1)
    {
        Assert.Equal(expected.Length, actual.Length);
        var worst = LargestError(expected, actual, unit);
        TestContext.Current.TestOutputHelper?.WriteLine($"{precision}: largest error {worst:E2}, limit {Limit(precision):E0}");

        // A comparison with NaN is false, so this also rejects NaN.
        Assert.True(worst <= Limit(precision), $"The largest error is {worst:E2} in {precision} precision.");
    }

    /// <summary>Gives the largest |a - e| / (unit + |e|).</summary>
    public static double LargestError(double[] expected, double[] actual, double unit = 1)
    {
        var worst = 0.0;
        for (var i = 0; i < expected.Length; i++)
        {
            // Math.Max keeps NaN.
            worst = Math.Max(worst, Math.Abs(actual[i] - expected[i]) / (unit + Math.Abs(expected[i])));
        }

        return worst;
    }

    private static MemoryStream Save<TModel>(FittedPipeline<TModel> pipeline) where TModel : IRegressionModel
    {
        var file = new MemoryStream();
        pipeline.Save(file);
        file.Position = 0;
        return file;
    }
}
