// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics.AutomaticDifferentiation;

public sealed class PlanTests
{
    [Fact]
    public void BroadcastsReduceOverEveryExpandedAxis()
    {
        var graph = new DifferentiationGraph();
        var row = graph.Parameter(1, 3);
        var column = graph.Input(2, 1);
        var scalar = graph.Parameter(1, 1);
        var y = graph.Add(graph.Multiply(column, row), scalar);
        var plan = graph.Compile<double>(y);
        Assert.Equal((2, 3), (y.Rows, y.Columns));
        var pass = plan.Forward([1, 2], [3, 4, 5, -2], new double[plan.WorkspaceLength]);
        Assert.Equal([1, 2, 3, 4, 6, 8], pass.Output.ToArray());
        var gradients = pass.Backward([1, -1, 2, -2, 3, 1]);
        Assert.Equal([9, 11], gradients.Inputs.ToArray());
        Assert.Equal([-3, 5, 4, 4], gradients.Parameters.ToArray());
    }

    [Fact]
    public void GatherSnapshotsIndicesAndAccumulatesAtRepeatedRows()
    {
        var graph = new DifferentiationGraph();
        var x = graph.Input(3, 2);
        int[] indices = [2, 0, 2];
        var picked = graph.GatherRows(x, indices);
        Array.Fill(indices, 1);
        var plan = graph.Compile<double>(graph.Relu(picked));
        var pass = plan.Forward([0, 4, 1, 3, 2, -1], [], new double[plan.WorkspaceLength]);
        Assert.Equal([2, 0, 0, 4, 2, 0], pass.Output.ToArray());
        Assert.Equal([0, 4, 0, 0, 6, 0], pass.Backward([1, 2, 3, 4, 5, 6]).Inputs.ToArray());
        Assert.Equal([0, 4, 0, 0, 4, 0], pass.Backward(pass.Output).Inputs.ToArray());
        Assert.Equal([2, 0, 0, 4, 2, 0], pass.Output.ToArray());
    }

    [Fact]
    public void MatrixUsedOnBothSidesReceivesBothProductDerivatives()
    {
        var graph = new DifferentiationGraph();
        var a = graph.Parameter(2, 2);
        var plan = graph.Compile<double>(graph.MatMul(a, a));
        var pass = plan.Forward([], [1, 2, 3, 4], new double[plan.WorkspaceLength]);
        Assert.Equal([7, 10, 15, 22], pass.Output.ToArray());
        // The derivative of trace(A²) is 2 Aᵀ.
        Assert.Equal([2, 6, 4, 8], pass.Backward([1, 0, 0, 1]).Parameters.ToArray());
    }

    [Fact]
    public void SharedIntermediatesRetainContributionsAcrossBranchesAndSeeds()
    {
        var graph = new DifferentiationGraph();
        var x = graph.Input(1, 2);
        var bias = graph.Parameter(1, 1);
        var a = graph.Add(x, bias);
        var square = graph.Multiply(a, a);
        var twice = graph.Add(a, a);
        var plan = graph.Compile<double>(graph.Add(graph.Add(square, twice), a));
        var workspace = Enumerable.Repeat(double.NaN, plan.WorkspaceLength + 1).ToArray();
        var pass = plan.Forward([2, -4], [1], workspace);
        Assert.Equal([18, 0], pass.Output.ToArray());
        var first = pass.Backward([1, 2]);
        Assert.Equal([9, -6], first.Inputs.ToArray());
        Assert.Equal(3, first.Parameters[0]);
        var second = pass.Backward([-1, 0]);
        Assert.Equal([-9, 0], second.Inputs.ToArray());
        Assert.Equal(-9, second.Parameters[0]);
        Assert.Equal([18, 0], pass.Output.ToArray());
        Assert.True(double.IsNaN(workspace[^1]));
    }

    [Fact]
    public void UnusedBranchesAreSkippedAndLaterGraphChangesDoNotAffectAPlan()
    {
        var graph = new DifferentiationGraph();
        var x = graph.Input(1, 2);
        var ignored = graph.Parameter(1, 1);
        graph.Multiply(ignored, ignored);
        var sum = graph.Sum(x);
        var unused = graph.Input(1, 1);
        var plan = graph.Compile<double>(sum);
        var later = graph.Parameter(2, 1);
        graph.MatMul(x, later);
        Assert.Equal(2, unused.Offset);
        Assert.Equal(1, later.Offset);
        Assert.Equal(3, plan.InputLength);
        Assert.Equal(1, plan.ParameterLength);
        var pass = plan.Forward([2, 3, 4], [double.MaxValue], new double[plan.WorkspaceLength]);
        Assert.Equal(5, pass.Output[0]);
        var derivatives = pass.Backward();
        Assert.Equal([1, 1, 0], derivatives.Inputs.ToArray());
        Assert.Equal([0d], derivatives.Parameters.ToArray());
    }

    [Fact]
    public void ASlotCanBeTheOutputWithoutAnyOperations()
    {
        var graph = new DifferentiationGraph();
        graph.Parameter(1, 1);
        var p = graph.Parameter(1, 2);
        graph.Input(1, 1);
        var plan = graph.Compile<float>(p);
        var pass = plan.Forward([5], [-1, 2, 3], new float[plan.WorkspaceLength]);
        Assert.Equal([2f, 3f], pass.Output.ToArray());
        var gradients = pass.Backward([0.5f, -2]);
        Assert.Equal([0f, 0.5f, -2f], gradients.Parameters.ToArray());
        Assert.Equal([0f], gradients.Inputs.ToArray());
    }

    [Fact]
    public void DeepAdditionsReuseStorageAndDoNotRecurse()
    {
        var graph = new DifferentiationGraph();
        var x = graph.Input(1, 1);
        Variable value = x;
        for (var i = 0; i < 10000; i++)
        {
            value = graph.Add(value, x);
        }

        var plan = graph.Compile<double>(value);
        Assert.InRange(plan.WorkspaceLength, 1, 4);
        var pass = plan.Forward([2], [], new double[plan.WorkspaceLength]);
        Assert.Equal(20002, pass.Output[0]);
        Assert.Equal(10001, pass.Backward().Inputs[0]);
    }

    [Fact]
    public void GraphRejectsInvalidShapesIndicesForeignVariablesAndSizeOverflow()
    {
        var graph = new DifferentiationGraph();
        var x = graph.Input(2, 3);
        var y = graph.Parameter(4, 2);
        var other = new DifferentiationGraph().Input(2, 3);
        Assert.Throws<ArgumentNullException>(() => graph.Multiply(null!, x));
        Assert.Throws<ArgumentException>(() => graph.Add(x, other));
        Assert.Throws<ArgumentException>(() => graph.Compile<double>(other));
        Assert.Throws<ArgumentException>(() => graph.Add(x, y));
        Assert.Throws<ArgumentException>(() => graph.Multiply(y, x));
        Assert.Throws<ArgumentException>(() => graph.MatMul(x, y));
        Assert.Throws<ArgumentException>(() => graph.GatherRows(x, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.GatherRows(x, [0, -1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.GatherRows(x, [2]));
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.Input(0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => graph.Parameter(1, -1));
        Assert.Throws<NotSupportedException>(() => graph.Compile<Half>(x));
        Assert.Throws<OverflowException>(() => graph.Input(int.MaxValue, 2));
        Assert.Throws<OverflowException>(() => graph.Parameter(int.MaxValue, 1));
        Assert.Equal(8, graph.Parameter(1, 1).Offset);
        var wide = graph.Input(1, 50000);
        var tall = graph.Parameter(50000, 1);
        Assert.Throws<OverflowException>(() => graph.MatMul(tall, wide));
        Assert.Throws<OverflowException>(() => graph.Add(wide, tall));
        var big = graph.Input(1, int.MaxValue / 2);
        Assert.Throws<OverflowException>(() => graph.Compile<double>(graph.Relu(big)));
    }

    [Fact]
    public void SupportAgreesWithCompile()
    {
        Check<float>(supported: true);
        Check<double>(supported: true);
        Check<Half>(supported: false);

        static void Check<T>(bool supported) where T : struct, IFloatingPointIeee754<T>
        {
            Assert.Equal(supported, DifferentiationGraph.IsSupported<T>());
            var graph = new DifferentiationGraph();
            var output = graph.Relu(graph.Input(1, 1));
            if (supported)
            {
                var plan = graph.Compile<T>(output);
                Assert.Equal(T.One, plan.Forward([T.One], [], new T[plan.WorkspaceLength]).Output[0]);
            }
            else
            {
                Assert.Throws<NotSupportedException>(() => graph.Compile<T>(output));
            }
        }
    }

    // The README has this method. If it changes here, change it there too.
    [Fact]
    public void AGenericCallerChoosesAPrecisionBeforeItCompiles()
    {
        Assert.Equal(6, Slope<Half>(3));
        // Doubling is exact, so each result shows the precision that held the input.
        Assert.Equal(0.2, Slope<double>(0.1));
        Assert.Equal(0.2f, Slope<float>(0.1));
        Assert.Equal(0.2, Slope<Half>(0.1));

        static double Slope<T>(double at) where T : struct, IFloatingPointIeee754<T>
        {
            if (!DifferentiationGraph.IsSupported<T>())
            {
                return Slope<double>(at);
            }

            var graph = new DifferentiationGraph();
            var x = graph.Input(1, 1);
            var plan = graph.Compile<T>(graph.Multiply(x, x));
            var pass = plan.Forward([T.CreateChecked(at)], [], new T[plan.WorkspaceLength]);
            return double.CreateChecked(pass.Backward().Inputs[0]);
        }
    }

    [Fact]
    public void ForwardAndBackwardCheckLengthsFinitenessAndAliasing()
    {
        var graph = new DifferentiationGraph();
        var plan = graph.Compile<float>(graph.Add(graph.Input(1, 2), graph.Parameter(1, 1)));
        var workspace = Enumerable.Repeat(9f, plan.WorkspaceLength).ToArray();
        Assert.Throws<ArgumentException>(() => plan.Forward([1], [2], workspace));
        Assert.Throws<ArgumentException>(() => plan.Forward([1, 2], [], workspace));
        Assert.Throws<ArgumentException>(() => plan.Forward([1, 2], [3], workspace.AsSpan(1)));
        Assert.Throws<ArgumentException>(() => plan.Forward(workspace.AsSpan(1, 2), [3], workspace));
        Assert.Throws<ArgumentException>(() => plan.Forward([1, 2], workspace.AsSpan(0, 1), workspace));
        Assert.Throws<ArgumentException>(() => plan.Forward([1, float.NaN], [3], workspace));
        Assert.Throws<ArgumentException>(() => plan.Forward([1, 2], [float.NegativeInfinity], workspace));
        Assert.All(workspace, v => Assert.Equal(9f, v));
        Assert.Throws<InvalidOperationException>(() => plan.Forward([1, 2], [0], workspace).Backward());
        Assert.Throws<ArgumentException>(() => plan.Forward([1, 2], [0], workspace).Backward([1]));
        Assert.Throws<ArgumentException>(() => plan.Forward([1, 2], [0], workspace).Backward([1, float.NaN]));
        Assert.Throws<ArgumentException>(() =>
            plan.Forward([1, 2], [0], workspace).Backward(workspace.AsSpan(workspace.Length - 2)));
    }

    [Fact]
    public void NonfiniteIntermediatesAndAdjointsAreRejectedAndTheWorkspaceRecovers()
    {
        var graph = new DifferentiationGraph();
        var x = graph.Input(1, 1);
        var plan = graph.Compile<double>(graph.Relu(graph.Multiply(x, x)));
        var workspace = new double[plan.WorkspaceLength];
        Assert.Throws<OverflowException>(() => plan.Forward([double.MaxValue], [], workspace));
        Assert.Throws<OverflowException>(() => plan.Forward([2], [], workspace).Backward([double.MaxValue]));
        var pass = plan.Forward([3], [], workspace);
        Assert.Equal(9, pass.Output[0]);
        Assert.Equal(6, pass.Backward().Inputs[0]);
    }

    [Fact]
    public void ADefaultEvaluationHasNoOutput()
    {
        Assert.Equal(0, default(Evaluation<double>).Output.Length);
        Assert.Equal(0, default(Evaluation<float>).Output.Length);
    }

    [Fact]
    public void ADefaultEvaluationRejectsAScalarReversePass()
    {
        AssertAsksForForward(() => default(Evaluation<double>).Backward());
        AssertAsksForForward(() => default(Evaluation<float>).Backward());
    }

    // The state is wrong whatever the seed holds, so its length and values must not change the exception.
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(1, double.NaN)]
    public void ADefaultEvaluationRejectsEverySeed(int length, double value)
    {
        AssertAsksForForward(() => default(Evaluation<double>).Backward(Enumerable.Repeat(value, length).ToArray()));
        AssertAsksForForward(() => default(Evaluation<float>).Backward(Enumerable.Repeat((float)value, length).ToArray()));
    }

    private static void AssertAsksForForward(Action backward)
    {
        var exception = Assert.Throws<InvalidOperationException>(backward);
        Assert.Contains("DifferentiationPlan<T>.Forward", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ANonscalarOutputStillAsksForAnExplicitGradient()
    {
        var graph = new DifferentiationGraph();
        var plan = graph.Compile<double>(graph.Relu(graph.Input(1, 2)));
        var workspace = new double[plan.WorkspaceLength];
        var state = Assert.Throws<InvalidOperationException>(() => plan.Forward([1, 2], [], workspace).Backward());
        Assert.Contains("explicit gradient", state.Message, StringComparison.Ordinal);
        var seed = Assert.Throws<ArgumentException>(() => plan.Forward([1, 2], [], workspace).Backward([]));
        Assert.Equal("outputGradient", seed.ParamName);
    }

    [Fact]
    public void AScalarPassCanRepeatItsReversePass()
    {
        var graph = new DifferentiationGraph();
        var x = graph.Input(1, 2);
        var plan = graph.Compile<double>(graph.Sum(graph.Multiply(x, x)));
        var pass = plan.Forward([3, -5], [], new double[plan.WorkspaceLength]);
        Assert.Equal([34], pass.Output.ToArray());
        Assert.Equal([6, -10], pass.Backward().Inputs.ToArray());
        Assert.Equal([12, -20], pass.Backward([2]).Inputs.ToArray());
        Assert.Equal([6, -10], pass.Backward().Inputs.ToArray());
        Assert.Equal([34], pass.Output.ToArray());
    }
}
