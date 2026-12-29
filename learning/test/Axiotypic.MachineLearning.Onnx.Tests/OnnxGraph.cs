// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;

namespace Axiotypic.MachineLearning.Onnx;

/// <summary>Runs an exported graph in ONNX Runtime on the CPU.</summary>
internal sealed class OnnxGraph : IDisposable
{
    private readonly SessionOptions _options;

    public OnnxGraph(byte[] model, bool optimize = true)
    {
        SkipWithoutNativeFile();

        // The official builds for Windows can report usage to Microsoft. A test must not.
        OrtEnv.Instance().DisableTelemetryEvents();
        _options = new SessionOptions
        {
            GraphOptimizationLevel = optimize ? GraphOptimizationLevel.ORT_ENABLE_ALL : GraphOptimizationLevel.ORT_DISABLE_ALL,
        };
        Session = new InferenceSession(model, _options);
    }

    public InferenceSession Session { get; }

    /// <summary>Runs the graph on the rows, which it first rounds if the graph has single precision.</summary>
    public double[] Run(Tensor<double> rows, OnnxPrecision precision, string output = OnnxExporter.Output)
    {
        long[] shape = [rows.Lengths[0], rows.Lengths[1]];
        var values = new double[rows.FlattenedLength];
        rows.FlattenTo(values);
        return precision == OnnxPrecision.Double
            ? Run(values, shape, output)
            : Array.ConvertAll(Run(Array.ConvertAll(values, value => (float)value), shape, output), value => (double)value);
    }

    public void Dispose()
    {
        Session.Dispose();
        _options.Dispose();
    }

    private T[] Run<T>(T[] values, long[] shape, string output) where T : unmanaged
    {
        using var input = OrtValue.CreateTensorValueFromMemory(values, shape);
        using var options = new RunOptions();
        using var results = Session.Run(options, [OnnxExporter.Input], [input], [output]);
        var type = results[0].GetTensorTypeAndShape();
        Assert.Equal([shape[0], output == OnnxExporter.Output ? 1 : shape[1]], type.Shape);
        return results[0].GetTensorDataAsSpan<T>().ToArray();
    }

    // Name the platforms rather than catch a failed load, so that a load that should work cannot turn into a skip.
    private static void SkipWithoutNativeFile()
    {
        var architecture = RuntimeInformation.ProcessArchitecture;
        var musl = RuntimeInformation.RuntimeIdentifier.Contains("musl", StringComparison.Ordinal);
        var supported = architecture == Architecture.Arm64
            ? OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() || (OperatingSystem.IsLinux() && !musl)
            : architecture == Architecture.X64 && (OperatingSystem.IsWindows() || (OperatingSystem.IsLinux() && !musl));
        Assert.SkipUnless(supported,
            $"Microsoft.ML.OnnxRuntime has no native file for {RuntimeInformation.RuntimeIdentifier}.");
    }
}
