// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Numerics.AutomaticDifferentiation;

public sealed class ReferenceTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("reverse_mode.json").GetProperty("cases");

    public static TheoryData<string> Cases => ReferenceFile.Names(s_cases);

    [Theory]
    [MemberData(nameof(Cases))]
    public void SharedWeightsAndRepeatedRowsMatchNumPyAndSciPy(string name)
    {
        var data = ReferenceFile.Find(s_cases, name);
        Check<double>(data, 2e-14);
        Check<float>(data, 2e-6);
    }

    private static void Check<T>(JsonElement data, double tolerance) where T : struct, IFloatingPointIeee754<T>
    {
        T[] Values(string name) => Array.ConvertAll(ReferenceFile.Doubles(data.GetProperty(name)), T.CreateChecked);
        int[] Indices(string name) => [.. data.GetProperty(name).EnumerateArray().Select(x => x.GetInt32())];

        var n = data.GetProperty("width").GetInt32();
        var rows = Indices("rows");
        var labels = Indices("labels");
        var graph = new DifferentiationGraph();
        var x = graph.Input(4, n);
        var w = graph.Parameter(n, n);
        var b = graph.Parameter(1, n);
        var scale = graph.Parameter(1, 1);
        var h = graph.Relu(graph.Add(graph.MatMul(x, w), b));
        var scores = graph.Add(graph.MatMul(graph.GatherRows(h, rows), w), b);
        var plan = graph.Compile<T>(graph.Add(scores, graph.Multiply(scale, graph.GatherRows(x, rows))));
        Assert.Equal(0, w.Offset);
        Assert.Equal(n * n, b.Offset);
        Assert.Equal(n * n + n, scale.Offset);
        Assert.Equal(n * n + n + 1, plan.ParameterLength);

        var pass = plan.Forward(Values("inputs"), Values("parameters"), new T[plan.WorkspaceLength]);
        Compare("output", pass.Output);
        var seed = new T[plan.Output.Length];
        var loss = Losses.CrossEntropyFromLogits(new ReadOnlyTensorSpan<T>(pass.Output, [rows.Length, n]), labels,
            new TensorSpan<T>(seed, [rows.Length, n]));
        Assert.Equal(data.GetProperty("loss").GetDouble(), loss, tolerance);
        Compare("seed", seed);
        var gradients = pass.Backward(seed);
        Compare("input_gradient", gradients.Inputs);
        Compare("parameter_gradient", gradients.Parameters);
        Compare("output", pass.Output);

        void Compare(string key, ReadOnlySpan<T> actual)
        {
            var expected = ReferenceFile.Doubles(data.GetProperty(key));
            Assert.Equal(expected.Length, actual.Length);
            for (var i = 0; i < actual.Length; i++)
            {
                Assert.Equal(expected[i], double.CreateChecked(actual[i]), tolerance);
            }
        }
    }
}
