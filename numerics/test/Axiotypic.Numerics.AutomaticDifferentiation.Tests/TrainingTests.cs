// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics.AutomaticDifferentiation;

public sealed class TrainingTests
{
    [Fact]
    public void TwoLayerClassifierLearnsAndResumesWithAnIndependentAdamCopy()
    {
        var graph = new DifferentiationGraph();
        var x = graph.Input(4, 1);
        var hidden = graph.Relu(graph.Add(graph.MatMul(x, graph.Parameter(1, 2)), graph.Parameter(1, 2)));
        var scores = graph.Add(graph.MatMul(hidden, graph.Parameter(2, 2)), graph.Parameter(1, 2));
        var plan = graph.Compile<float>(scores);
        var state = Optimizers.Adam(0.05).Start<float>([-0.5f, 0.5f, 0, 0, 0, 0, 0, 0, 0, 0]);
        var workspace = new float[plan.WorkspaceLength];
        var seed = new float[8];
        Assert.Equal(Math.Log(2), Step(state));
        for (var i = 1; i < 20; i++)
        {
            Step(state);
        }

        var resumed = state.Copy();
        double loss = 0;
        for (var i = 20; i < 60; i++)
        {
            loss = Step(state);
            Assert.Equal(loss, Step(resumed));
        }

        Assert.InRange(loss, 0, 0.005);
        Assert.Equal(60, resumed.StepCount);
        Assert.Equal(state.Parameters.ToArray(), resumed.Parameters.ToArray());

        double Step(OptimizerState<float> optimizer)
        {
            var pass = plan.Forward([-2, -1, 1, 2], optimizer.Parameters, workspace);
            var loss = Losses.CrossEntropyFromLogits(new ReadOnlyTensorSpan<float>(pass.Output, [4, 2]),
                [0, 0, 1, 1], new TensorSpan<float>(seed, [4, 2]));
            optimizer.Step(pass.Backward(seed).Parameters);
            return loss;
        }
    }

    [Fact]
    public void SharedNonlinearGraphMatchesEveryCentralDifference()
    {
        var graph = new DifferentiationGraph();
        var x = graph.Input(2, 2);
        var w = graph.Parameter(2, 2);
        var bias = graph.Parameter(1, 2);
        var a = graph.Add(graph.MatMul(x, w), bias);
        var b = graph.Multiply(a, a);
        var y = graph.Add(graph.MatMul(graph.Relu(a), w), b);
        var plan = graph.Compile<double>(graph.Sum(graph.Multiply(y, a)));
        var workspace = new double[plan.WorkspaceLength];
        double[] inputs = [1, 2, -1, 3];
        double[] parameters = [0.5, 0.75, -0.25, 0.5, 0.125, -1];
        var gradient = plan.Forward(inputs, parameters, workspace).Backward();
        var dx = gradient.Inputs.ToArray();
        var dp = gradient.Parameters.ToArray();
        Check(inputs, dx);
        Check(parameters, dp);

        void Check(double[] values, double[] expected)
        {
            const double h = 1e-5;
            for (var i = 0; i < values.Length; i++)
            {
                var x0 = values[i];
                values[i] = x0 + h;
                var above = plan.Forward(inputs, parameters, workspace).Output[0];
                values[i] = x0 - h;
                var below = plan.Forward(inputs, parameters, workspace).Output[0];
                values[i] = x0;
                Assert.Equal((above - below) / (2 * h), expected[i], 1e-8);
            }
        }
    }

    [Fact]
    public void LargeMatrixProductAgreesWithADirectionalDerivativeForBothOperands()
    {
        var graph = new DifferentiationGraph();
        var y = graph.MatMul(graph.Input(67, 17), graph.Parameter(17, 9));
        var plan = graph.Compile<double>(y);
        var rng = new Philox(712);
        double[] Vector(int n) => [.. Enumerable.Range(0, n).Select(_ => rng.NextDouble() - 0.5)];

        var x = Vector(plan.InputLength);
        var w = Vector(plan.ParameterLength);
        var v = Vector(y.Length);
        var u = Vector(x.Length);
        var t = Vector(w.Length);
        var workspace = new double[plan.WorkspaceLength];
        var gradient = plan.Forward(x, w, workspace).Backward(v);
        var expected = TensorPrimitives.Dot(gradient.Inputs, u) + TensorPrimitives.Dot(gradient.Parameters, t);
        const double h = 1e-5;
        Assert.Equal(expected, (Objective(h) - Objective(-h)) / (2 * h), 1e-8);

        double Objective(double step)
        {
            var a = x.Zip(u, (p, d) => p + step * d).ToArray();
            var b = w.Zip(t, (p, d) => p + step * d).ToArray();
            return TensorPrimitives.Dot(plan.Forward(a, b, workspace).Output, v);
        }
    }

    [Fact]
    public void APlanCanRunConcurrentlyWithDifferentDataAndWorkspaces()
    {
        var graph = new DifferentiationGraph();
        var x = graph.Input(1, 2);
        var w = graph.Parameter(2, 1);
        var plan = graph.Compile<double>(graph.Relu(graph.MatMul(x, w)));
        Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            var pass = plan.Forward([i, 1], [2, -10], new double[plan.WorkspaceLength]);
            Assert.Equal(Math.Max(2 * i - 10, 0), pass.Output[0]);
            var gradient = pass.Backward();
            Assert.Equal(i > 5 ? i : 0, gradient.Parameters[0]);
            Assert.Equal(i > 5 ? 1 : 0, gradient.Parameters[1]);
            Assert.Equal(i > 5 ? 2 : 0, gradient.Inputs[0]);
        });
    }

    [Fact]
    public void RepeatedForwardAndReversePassesAllocateNoManagedMemory()
    {
        var graph = new DifferentiationGraph();
        var x = graph.Input(16, 8);
        var w = graph.Parameter(8, 8);
        var b = graph.Parameter(1, 8);
        var z = graph.Relu(graph.Add(graph.MatMul(x, w), b));
        var rows = graph.GatherRows(z, [2, 0, 2, 5]);
        var plan = graph.Compile<double>(graph.Sum(graph.Multiply(rows, rows)));
        var workspace = new double[plan.WorkspaceLength];
        var inputs = Enumerable.Repeat(1d, plan.InputLength).ToArray();
        var parameters = Enumerable.Repeat(1d, plan.ParameterLength).ToArray();
        double Run() => plan.Forward(inputs, parameters, workspace).Backward().Parameters[0];
        Assert.Equal(72, Run());
        var before = AllocationCounter.Start();
        double sum = 0;
        for (var i = 0; i < 100; i++)
        {
            sum += Run();
        }

        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(7200, sum);
        Assert.Equal(0, bytes);
    }
}
