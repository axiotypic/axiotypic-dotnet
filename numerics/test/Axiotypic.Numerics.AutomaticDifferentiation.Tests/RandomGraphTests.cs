// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics.AutomaticDifferentiation;

// Compares plans with a direct evaluation that gives every value and derivative its own array. The data are small
// integers, so all sums and products are exact and their order cannot change a result.
public sealed class RandomGraphTests
{
    private const int GraphCount = 500;

    [Fact]
    public void RandomGraphsMatchADirectEvaluation()
    {
        for (var seed = 0; seed < GraphCount; seed++)
        {
            var random = new Philox(seed);
            Check(DirectGraph.Random(random), random, $"Graph {seed}");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EveryPairOfBroadcastShapesMatchesADirectEvaluation(bool multiply)
    {
        var random = new Philox(GraphCount);
        var kind = multiply ? Kind.Multiply : Kind.Add;
        // Lengths below one vector, lengths that fill one, and lengths that leave a remainder.
        foreach (var rows in new[] { 1, 2, 19 })
        {
            foreach (var columns in new[] { 1, 2, 3, 4, 7, 16, 19 })
            {
                (int Rows, int Columns)[] shapes = [(rows, columns), (1, columns), (rows, 1), (1, 1)];
                foreach (var left in shapes)
                {
                    foreach (var right in shapes)
                    {
                        var direct = new DirectGraph(random);
                        direct.AddOperation(kind,
                            direct.AddSlot(Kind.Input, left.Rows, left.Columns),
                            direct.AddSlot(Kind.Parameter, right.Rows, right.Columns));
                        Check(direct, random, $"{kind} of {left} and {right}");
                    }
                }
            }
        }
    }

    private static void Check(DirectGraph direct, Philox random, string name)
    {
        var first = Integers(random, direct.Output.Value.Length);
        var second = Integers(random, first.Length);
        var expected = new[] { direct.Backward(first), direct.Backward(second) };
        Assert.True(direct.Magnitude < 1 << 24, $"{name} is not exact in single precision.");
        Check<double>(direct, [first, second], expected, name);
        Check<float>(direct, [first, second], expected, name);
    }

    private static void Check<T>(DirectGraph direct, double[][] seeds, double[][] expected, string name)
        where T : struct, IFloatingPointIeee754<T>
    {
        var plan = direct.Graph.Compile<T>(direct.Output.Variable);
        var inputs = Convert<T>(direct.Join(Kind.Input, node => node.Value));
        var parameters = Convert<T>(direct.Join(Kind.Parameter, node => node.Value));
        var workspace = new T[plan.WorkspaceLength];
        // Nothing may depend on what an earlier use left in the workspace.
        Array.Fill(workspace, T.NaN);
        var pass = plan.Forward(inputs, parameters, workspace);
        AssertEqual(direct.Output.Value, pass.Output, name);
        for (var i = 0; i < seeds.Length; i++)
        {
            var gradients = pass.Backward(Convert<T>(seeds[i]));
            AssertEqual(expected[i].AsSpan(0, inputs.Length), gradients.Inputs, name);
            AssertEqual(expected[i].AsSpan(inputs.Length), gradients.Parameters, name);
            AssertEqual(direct.Output.Value, pass.Output, name);
        }
    }

    private static void AssertEqual<T>(ReadOnlySpan<double> expected, ReadOnlySpan<T> actual, string name)
        where T : struct, IFloatingPointIeee754<T>
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < actual.Length; i++)
        {
            Assert.True(T.CreateChecked(expected[i]) == actual[i],
                $"{name}, {typeof(T).Name}, element {i}: expected {expected[i]}, found {actual[i]}.");
        }
    }

    private static T[] Convert<T>(double[] values) where T : struct, IFloatingPointIeee754<T> =>
        Array.ConvertAll(values, T.CreateChecked);

    private static double[] Integers(Philox random, int length)
    {
        var values = new double[length];
        for (var i = 0; i < length; i++)
        {
            values[i] = random.NextInt32(5) - 2;
        }

        return values;
    }

    private enum Kind
    {
        Input,
        Parameter,
        Add,
        Multiply,
        MatMul,
        Relu,
        Sum,
        GatherRows,
    }

    private sealed record Node(Kind Kind, Variable Variable, Node? Left = null, Node? Right = null, int[]? Picked = null)
    {
        public double[] Value { get; } = new double[Variable.Length];
        public double[] Gradient { get; } = new double[Variable.Length];

        // The entry of this operand that supplies element (i, j) of a broadcast result.
        public int Source(int i, int j) =>
            (Variable.Rows == 1 ? 0 : i) * Variable.Columns + (Variable.Columns == 1 ? 0 : j);
    }

    private sealed class DirectGraph
    {
        private const double LargestValue = 1 << 10;
        private readonly Philox _random;
        private readonly List<Node> _nodes = [];
        private int _outputFromEnd = 1;

        public DirectGraph(Philox random) => _random = random;

        public DifferentiationGraph Graph { get; } = new();

        // The newest node, unless a random graph picks another.
        public Node Output => _nodes[^_outputFromEnd];

        // The sum of the magnitudes of all terms. No partial sum exceeds it, whatever the order.
        public double Magnitude { get; private set; }

        // Joins one array of each slot of a kind, in the order that the graph declared them.
        public double[] Join(Kind slots, Func<Node, double[]> select) =>
            [.. _nodes.Where(node => node.Kind == slots).SelectMany(select)];

        // Returns the input derivatives, then the parameter derivatives.
        public double[] Backward(double[] seed)
        {
            foreach (var node in _nodes)
            {
                Array.Clear(node.Gradient);
            }

            seed.CopyTo(Output.Gradient, 0);
            for (var i = _nodes.Count - 1; i >= 0; i--)
            {
                Propagate(_nodes[i]);
            }

            return [.. Join(Kind.Input, node => node.Gradient), .. Join(Kind.Parameter, node => node.Gradient)];
        }

        public static DirectGraph Random(Philox random)
        {
            var graph = new DirectGraph(random);
            int[] sizes = [1, 1 + random.NextInt32(9), 1 + random.NextInt32(20)];

            // Slots can also appear after operations. Some nodes stay unused, and some are used several times.
            for (var i = 0; i < 15; i++)
            {
                if (i < 3 || random.NextInt32(6) == 0)
                {
                    graph.AddSlot(random.NextInt32(2) == 0 ? Kind.Parameter : Kind.Input, Pick(sizes), Pick(sizes));
                }
                else
                {
                    graph.TryAddRandomOperation();
                }
            }

            graph._outputFromEnd = 1 + random.NextInt32(3);
            return graph;

            int Pick(int[] values) => values[random.NextInt32(values.Length)];
        }

        public Node AddSlot(Kind kind, int rows, int columns)
        {
            var node = new Node(kind, kind == Kind.Parameter ? Graph.Parameter(rows, columns) : Graph.Input(rows, columns));
            Integers(_random, node.Value.Length).CopyTo(node.Value, 0);
            _nodes.Add(node);
            return node;
        }

        public void AddOperation(Kind kind, Node left, Node? right = null, int[]? picked = null)
        {
            var x = left.Variable;
            var variable = kind switch
            {
                Kind.Add => Graph.Add(x, right!.Variable),
                Kind.Multiply => Graph.Multiply(x, right!.Variable),
                Kind.MatMul => Graph.MatMul(x, right!.Variable),
                Kind.Relu => Graph.Relu(x),
                Kind.Sum => Graph.Sum(x),
                _ => Graph.GatherRows(x, picked),
            };
            // The evaluation below takes its bounds from the result, so check its shape first.
            var (rows, columns) = kind switch
            {
                Kind.MatMul => (x.Rows, right!.Variable.Columns),
                Kind.Sum => (1, 1),
                Kind.GatherRows => (picked!.Length, x.Columns),
                _ => (Math.Max(x.Rows, right?.Variable.Rows ?? 1), Math.Max(x.Columns, right?.Variable.Columns ?? 1)),
            };
            Assert.Equal((rows, columns), (variable.Rows, variable.Columns));
            var node = new Node(kind, variable, left, right, picked);
            Evaluate(node);
            // The graph keeps an operation that is left out here. It is then one more unreachable branch.
            if (node.Value.Max(Math.Abs) <= LargestValue)
            {
                _nodes.Add(node);
            }
        }

        private void TryAddRandomOperation()
        {
            var kind = (Kind)_random.NextInt32((int)Kind.Add, (int)Kind.GatherRows + 1);
            var left = _nodes[_random.NextInt32(_nodes.Count)];
            var x = left.Variable;
            if (kind is Kind.Add or Kind.Multiply or Kind.MatMul)
            {
                Node[] candidates = [.. _nodes.Where(node =>
                    kind == Kind.MatMul ? node.Variable.Rows == x.Columns : Broadcasts(x, node.Variable))];
                if (candidates.Length != 0)
                {
                    AddOperation(kind, left, candidates[_random.NextInt32(candidates.Length)]);
                }
            }
            else
            {
                int[]? picked = kind == Kind.GatherRows
                    ? [.. Enumerable.Range(0, 1 + _random.NextInt32(6)).Select(_ => _random.NextInt32(x.Rows))]
                    : null;
                AddOperation(kind, left, picked: picked);
            }
        }

        private static bool Broadcasts(Variable a, Variable b) =>
            (a.Rows == b.Rows || a.Rows == 1 || b.Rows == 1) &&
            (a.Columns == b.Columns || a.Columns == 1 || b.Columns == 1);

        private void Evaluate(Node node) => Visit(node, (left, right, k) => Add(ref node.Value[k], node.Kind switch
        {
            Kind.Add => node.Left!.Value[left] + node.Right!.Value[right],
            Kind.Multiply or Kind.MatMul => node.Left!.Value[left] * node.Right!.Value[right],
            Kind.Relu => Math.Max(0, node.Left!.Value[left]),
            _ => node.Left!.Value[left],
        }));

        private void Propagate(Node node) => Visit(node, (left, right, k) =>
        {
            var derivative = node.Gradient[k];
            var product = node.Kind is Kind.Multiply or Kind.MatMul;
            if (node.Kind != Kind.Relu || node.Left!.Value[left] > 0)
            {
                Add(ref node.Left!.Gradient[left], product ? derivative * node.Right!.Value[right] : derivative);
            }

            if (node.Right is not null)
            {
                Add(ref node.Right.Gradient[right], product ? derivative * node.Left!.Value[left] : derivative);
            }
        });

        private void Add(ref double sum, double term)
        {
            sum += term;
            Magnitude += Math.Abs(term);
        }

        // Calls the action once for each term of each element of the result.
        private static void Visit(Node node, Action<int, int, int> action)
        {
            if (node.Kind is Kind.Input or Kind.Parameter)
            {
                return;
            }

            var x = node.Left!.Variable;
            if (node.Kind == Kind.Sum)
            {
                for (var i = 0; i < x.Length; i++)
                {
                    action(i, 0, 0);
                }

                return;
            }

            for (var i = 0; i < node.Variable.Rows; i++)
            {
                for (var j = 0; j < node.Variable.Columns; j++)
                {
                    var k = i * node.Variable.Columns + j;
                    if (node.Kind == Kind.MatMul)
                    {
                        for (var m = 0; m < x.Columns; m++)
                        {
                            action(i * x.Columns + m, m * node.Variable.Columns + j, k);
                        }
                    }
                    else
                    {
                        action(node.Left.Source(node.Picked is null ? i : node.Picked[i], j),
                            node.Right?.Source(i, j) ?? 0, k);
                    }
                }
            }
        }
    }
}
