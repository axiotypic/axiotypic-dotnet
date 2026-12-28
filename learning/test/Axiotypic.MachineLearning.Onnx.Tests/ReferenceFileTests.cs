// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Axiotypic.MachineLearning.Onnx;

/// <summary>Compares the exporter with the files that <c>ReferenceValues/check.py</c> checks.</summary>
public sealed class ReferenceFileTests
{
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web) { WriteIndented = true, NewLine = "\n" };

    public static TheoryData<string, OnnxPrecision> Files => new()
    {
        { "ordinary", OnnxPrecision.Double },
        { "ordinary", OnnxPrecision.Single },
        { "extreme", OnnxPrecision.Double },
    };

    [Theory]
    [MemberData(nameof(Files))]
    public void TheSavedPipelineStillGivesTheCheckedGraph(string name, OnnxPrecision precision)
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "ReferenceValues");
        using var file = File.OpenRead(Path.Combine(folder, name + ".pipeline"));
        var pipeline = Pipeline.Load<RidgeRegressionModel>(file);
        var graph = OnnxName(name, precision);
        var model = File.ReadAllBytes(Path.Combine(folder, graph));
        Assert.Equal(model, OnnxExporter.Export(pipeline, precision));

        var recorded = Assert.Single(JsonSerializer.Deserialize<Recorded[]>(
            File.ReadAllText(Path.Combine(folder, "predictions.json")), s_json)!, item => item.Graph == graph);
        var rows = Example.Matrix(recorded.Rows[0].Length, [.. recorded.Rows.SelectMany(row => row)]);
        Example.CheckClose(recorded.Predictions, pipeline.Predict(rows), OnnxPrecision.Double);
        using var session = new OnnxGraph(model);
        Example.CheckClose(recorded.Predictions, session.Run(rows, precision), precision);
    }

    /// <summary>Writes the files again. Run it only after a change to the exporter that should change them.</summary>
    [Fact(Explicit = true)]
    public void WriteTheFiles()
    {
        // The second column is constant. In the other pipeline, the first needs more than one number for its mean and
        // the second has a subnormal scale, so that graph has every operator that the exporter can write.
        double[] centers = [1000.1, 5, -0.3];
        var ordinary = Example.Fit(Example.Rows(12, centers, [20, 0, 0.1]), [3, 1, 4, 1, 5, 9, 2, 6, 5, 3, 5, 8]);
        var large = Math.ScaleB(1, 53);
        const double small = double.Epsilon;
        var extreme = Example.Fit(Example.Matrix(2, large, small, large + 2, 5 * small, large, 9 * small, large + 2, 2 * small),
            [1, 2, 3, 5]);
        var folder = Path.Combine(SourceFolder(), "ReferenceValues");
        List<Recorded> recorded = [];
        foreach (var (name, precision) in Files.Select(row => row.Data))
        {
            var pipeline = name == "ordinary" ? ordinary : extreme;
            using (var file = File.Create(Path.Combine(folder, name + ".pipeline")))
            {
                pipeline.Save(file);
            }

            var rows = Example.Narrow(name == "ordinary"
                ? Example.Rows(6, centers, [20, 1, 0.1], seed: 1)
                : Example.Matrix(2, large, 0, large + 2, 7 * small, large + 6, 3 * small), precision);
            File.WriteAllBytes(Path.Combine(folder, OnnxName(name, precision)), OnnxExporter.Export(pipeline, precision));
            var columns = (int)rows.Lengths[1];
            var values = new double[rows.FlattenedLength];
            rows.FlattenTo(values);
            recorded.Add(new Recorded(OnnxName(name, precision), Example.Limit(precision), [.. values.Chunk(columns)],
                pipeline.Predict(rows)));
        }

        File.WriteAllText(Path.Combine(folder, "predictions.json"), JsonSerializer.Serialize(recorded, s_json) + "\n");
    }

    private static string OnnxName(string name, OnnxPrecision precision) =>
        name + (precision == OnnxPrecision.Double ? ".double.onnx" : ".single.onnx");

    private static string SourceFolder([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

    private sealed record Recorded(string Graph, double Limit, double[][] Rows, double[] Predictions);
}
