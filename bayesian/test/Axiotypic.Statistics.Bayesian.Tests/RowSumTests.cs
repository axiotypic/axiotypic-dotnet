// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.RandomNumbers;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks sums by row that run as one step, such as a + b × x + u[g] + v[g] × x.</summary>
/// <remarks>
/// A node that something else reads keeps a step of its own. So <see cref="Compare"/> gets separate steps for the same
/// expression by adding each node to the density again, times zero.
/// </remarks>
public sealed class RowSumTests
{
    private const double Tolerance = 1e-12;

    // Blocks start at 4,096 rows and hold 1,024. The last block of 4,097 rows has one row. The last case has several parts,
    // which begin and end inside a group.
    public static TheoryData<int, bool> Sizes
    {
        get
        {
            var data = new TheoryData<int, bool>();
            foreach (var rows in new[] { 15, 16, 1000, 4095, 4096, 4097, 5120, 5121, 20_000 })
            {
                data.Add(rows, true);
                data.Add(rows, false);
            }

            return data;
        }
    }

    // The expected values come from the formula of the density and its derivatives.
    [Theory]
    [MemberData(nameof(Sizes))]
    public void ALevelAndASlopeForEachGroupMatchTheFormula(int rows, bool sorted)
    {
        const int Empty = 2;
        var groups = Math.Max(4, rows / 9);
        var random = new Philox(rows);
        var (x, y) = (Uniform(random, rows), Uniform(random, rows));
        // No row belongs to the third group or to the last.
        int[] group = [.. Enumerable.Range(0, rows).Select(i => sorted ? (int)((long)i * (groups - 1) / rows) : random.NextInt32(0, groups - 1))
            .Select(g => g == Empty ? Empty + 1 : g)];
        if (groups == 4)
        {
            group = [.. group.Select(g => g % 2)];
        }

        var model = new Model();
        var a = model.Parameter("a", new Normal(0, 1));
        var b = model.Parameter("b", new Normal(0, 1));
        var level = model.Parameter("level", new Normal(0, 1), new Dimension("group", groups));
        var slope = model.Parameter("slope", new Normal(0, 1), new Dimension("group", groups));
        var columns = Expr.Constant(x);
        model.Observe("y", new Normal(a + (b * columns) + level[group] + (slope[group] * columns), 0.5), y);
        var target = model.Compile();

        // The residuals are near 3, so no sum over all the rows nearly cancels.
        double[] position = [-3, 0.3, .. Uniform(random, 2 * groups)];
        var density = new CompensatedSum();
        var expected = Enumerable.Range(0, position.Length).Select(_ => new CompensatedSum()).ToArray();
        for (var i = 0; i < position.Length; i++)
        {
            density.Add((-0.5 * position[i] * position[i]) - (0.5 * Math.Log(2 * Math.PI)));
            expected[i].Add(-position[i]);
        }

        for (var i = 0; i < rows; i++)
        {
            var (u, v) = (2 + group[i], 2 + groups + group[i]);
            var z = (y[i] - (position[0] + (position[1] * x[i]) + position[u] + (position[v] * x[i]))) / 0.5;
            density.Add((-0.5 * z * z) - Math.Log(0.5) - (0.5 * Math.Log(2 * Math.PI)));
            expected[0].Add(z / 0.5);
            expected[1].Add(z / 0.5 * x[i]);
            expected[u].Add(z / 0.5);
            expected[v].Add(z / 0.5 * x[i]);
        }

        foreach (var workers in new[] { 1, 2, 3, 8 })
        {
            var gradient = new double[position.Length];
            AssertClose(density.Value, target.Evaluate(position, gradient, workers, out _), Math.Abs(density.Value));
            // The slope of a small group can nearly cancel. Each group has a term near 10.
            for (var i = 0; i < gradient.Length; i++)
            {
                AssertClose(expected[i].Value, gradient[i], Math.Max(10, Math.Abs(expected[i].Value)));
            }

            Assert.Equal(-position[2 + Empty], gradient[2 + Empty]);
            Assert.Equal(-position[^1], gradient[^1]);
        }
    }

    [Theory]
    [InlineData("a lookup first")]
    [InlineData("a product first")]
    [InlineData("a scaled lookup first")]
    [InlineData("differences")]
    [InlineData("a difference of products")]
    [InlineData("nested sums")]
    [InlineData("the sum on the right")]
    [InlineData("a common factor of a lookup")]
    [InlineData("a row of parameters times a lookup")]
    [InlineData("two lookups in a product")]
    [InlineData("rows that cancel")]
    [InlineData("one operand in several terms")]
    [InlineData("a matrix product")]
    [InlineData("data looked up")]
    [InlineData("values from other steps")]
    public void EachKindOfTermMatchesSeparateSteps(string kind)
    {
        foreach (var rows in new[] { 16, 300, 4095, 4097, 9000 })
        {
            foreach (var average in new[] { 1, 7 })
            {
                var random = new Philox(rows);
                var x = Expr.Constant(Uniform(random, rows));
                var matrix = Uniform(random, 2 * rows);
                var elements = Math.Max(3, rows / average / 2);
                // With an average of one the lookups are in no order. Otherwise they come in runs.
                int[] group = average == 1
                    ? [.. Enumerable.Range(0, rows).Select(_ => random.NextInt32(0, elements))]
                    : [.. Enumerable.Range(0, rows).Select(i => i / average % elements)];
                int[] other = [.. Enumerable.Range(0, rows).Select(_ => random.NextInt32(0, elements))];
                Compare(random, $"{kind}, {rows} rows, runs of {average}", (model, keep) =>
                {
                    var a = model.Parameter("a", new Normal(0, 1));
                    var b = model.Parameter("b", new Normal(0, 1));
                    var u = model.Parameter("u", new Normal(0, 1), new Dimension("element", elements));
                    var v = model.Parameter("v", new Normal(0, 1), new Dimension("element", elements));
                    var row = model.Parameter("row", new Normal(0, 1), new Dimension("row", rows));
                    var pair = model.Parameter("pair", new Normal(0, 1), new Dimension("pair", 2));
                    Expr Add(Expr left, Expr right) => keep(left + right);
                    Expr Subtract(Expr left, Expr right) => keep(left - right);
                    Expr Times(Expr left, Expr right) => keep(left * right);
                    Expr U() => keep(u[group]);
                    Expr V() => keep(v[other]);
                    return kind switch
                    {
                        "a lookup first" => Add(Add(U(), a), Times(V(), x)),
                        "a product first" => Add(Add(Times(x, row), Times(b, x)), U()),
                        "a scaled lookup first" => Subtract(Times(x, U()), Times(b, V())),
                        "differences" => Subtract(Subtract(Subtract(Subtract(row, a), U()), V()), x),
                        "a difference of products" =>
                            Subtract(Subtract(Subtract(Subtract(a, Times(b, row)), Times(U(), x)), Times(V(), row)), Times(row, x)),
                        "nested sums" => Add(a, Add(Times(b, x), Add(U(), Add(V(), row)))),
                        "the sum on the right" => Subtract(a, Add(Add(U(), b), V())),
                        "a common factor of a lookup" => Subtract(Add(Times(a, U()), Times(V(), b)), Times(a, V())),
                        "a row of parameters times a lookup" => Add(Times(row, U()), Times(V(), row)),
                        "two lookups in a product" => Add(Times(U(), V()), a),
                        "rows that cancel" => Add(Subtract(row, row), U()),
                        "one operand in several terms" => Add(Add(Add(Times(row, row), row), Add(a, Times(a, row))), Times(a, U())),
                        "a matrix product" => Add(Dot(new ReadOnlyTensorSpan<double>(matrix, [rows, 2]), pair), Times(a, U())),
                        "data looked up" => Add(Times(a, keep(x[[.. group]])), U()),
                        _ => Add(Add(Times(Logistic(row), U()), Exp(Times(a, x))), LogLogistic(Add(V(), b))),
                    };
                });
            }
        }
    }

    // The data and the sum would be all that the whole graph holds for each row: 3,000 values and as many derivatives each.
    [Fact]
    public void JoinedNodesNeedNoSpace()
    {
        const int Rows = 3000;
        var random = new Philox(1);
        var model = new Model();
        var x = Expr.Constant(Uniform(random, Rows));
        var a = model.FreeParameter("a");
        var b = model.FreeParameter("b");
        var level = model.FreeParameter("level", new Dimension("group", 10));
        int[] group = [.. Enumerable.Range(0, Rows).Select(i => i % 10)];
        model.AddLogDensity(Sum(a + (b * x) + level[group] + (level[group] * x)));
        // Two parameters, ten levels, the data, the joined sum and the total.
        Assert.Equal(2 * (2 + 10 + Rows + Rows + 1), model.Compile().WorkspaceLength);
    }

    // At a = 1e200 a product overflows, and at b = 1e308 a partial sum does. Without the terms that cancel, the result would
    // be finite both times.
    [Theory]
    [InlineData(1000, 1)]
    [InlineData(20_000, 1)]
    [InlineData(20_000, 4)]
    public void AnOverflowOnTheWayRejectsThePosition(int rows, int workers)
    {
        var model = new Model();
        var a = model.FreeParameter("a");
        var b = model.FreeParameter("b");
        var large = new double[rows];
        large[^1] = 1e200;
        var x = Expr.Constant(large);
        var ones = Expr.Constant([.. Enumerable.Repeat(1.0, rows)]);
        // The logistic function is finite everywhere, so nothing after the sum refuses an infinity.
        model.AddLogDensity(Sum(LogLogistic(Logistic((b * ones) + (a * x) + (b * ones) - (a * x) - (b * ones)))));
        var target = model.Compile();
        foreach (var (position, isFinite) in new[]
        {
            (new double[] { 1, 1 }, true), ([1e200, 1], false), ([0, 1e307], true), ([0, 1e308], false),
        })
        {
            var gradient = new double[2];
            var density = target.Evaluate(position, gradient, workers, out var rejection);
            Assert.Equal(isFinite, double.IsFinite(density));
            Assert.Equal(isFinite, double.IsFinite(gradient[0]));
            Assert.False(rejection.FiniteDensity);
        }
    }

    // The second factor leaves -1e308 in each derivative. The step that reads the value last adds 1e308, and only then does
    // the product add -1.5e308. In the other order the derivative would overflow.
    [Theory]
    [InlineData(16, 1)]
    [InlineData(5000, 1)]
    [InlineData(20_000, 4)]
    public void TheDerivativesOfAnOperandAddUpInTheOrderOfSeparateSteps(int rows, int workers)
    {
        foreach (var sum in new Func<Expr, Expr>[] { x => x - (x * 1.5), x => (x * -1.5) + (Exp(x) - 1) })
        {
            var model = new Model();
            var x = model.FreeParameter("x", new Dimension("row", rows));
            model.AddLogDensity(Sum(1e308 * sum(x)));
            model.AddLogDensity(Sum(-1e308 * x));
            var gradient = new double[rows];
            Assert.Equal(0, model.Compile().Evaluate(new double[rows], gradient, workers, out _));
            Assert.All(gradient, slope => Assert.Equal(-1.5e308, slope, 1e294));
        }
    }

    // The difference of a value and itself has no derivative. Two opposite ones of 1e20 would erase the derivative that the
    // other factor has already added.
    [Theory]
    [InlineData(100)]
    [InlineData(5000)]
    public void ADifferenceOfOneValueKeepsOtherDerivatives(int rows)
    {
        var data = Uniform(new Philox(4), rows);
        var model = new Model();
        var a = model.FreeParameter("a");
        var row = model.FreeParameter("row", new Dimension("row", rows));
        model.AddLogDensity(Sum(1e20 * (row - row + (a * Expr.Constant(data)))));
        model.AddLogDensity(Sum(row * Expr.Constant(data)));
        var gradient = new double[rows + 1];
        Assert.True(double.IsFinite(model.Compile().Evaluate(Uniform(new Philox(5), rows + 1), gradient)));
        Assert.Equal(data, gradient[1..]);
    }

    [Theory]
    [InlineData(3000)]
    [InlineData(20_000)]
    public void AnEvaluationAllocatesNothing(int rows)
    {
        var random = new Philox(2);
        var x = Expr.Constant(Uniform(random, rows));
        int[] sorted = [.. Enumerable.Range(0, rows).Select(i => i / 8)];
        int[] mixed = [.. Enumerable.Range(0, rows).Select(_ => random.NextInt32(0, rows / 8))];
        var model = new Model();
        var a = model.Parameter("a", new Normal(0, 1));
        var level = model.Parameter("level", new Normal(0, 1), new Dimension("group", rows / 8));
        model.Observe("y", new Normal(a - (a * x) + level[sorted] - (a * level[mixed]) + (level[mixed] * x), 1), Uniform(random, rows));
        var target = model.Compile();
        var position = Uniform(random, target.CoordinateCount);
        var gradient = new double[position.Length];
        var workspace = new double[target.WorkspaceLength];
        target.Evaluate(position, gradient, workspace);
        var before = AllocationCounter.Start();
        target.Evaluate(position, gradient, workspace);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // The function builds the sum and passes each node that could join it to its second argument.
    private static void Compare(Philox random, string message, Func<Model, Func<Expr, Expr>, Expr> sum)
    {
        var joined = Compile(separate: false);
        var separate = Compile(separate: true);
        Assert.True(joined.WorkspaceLength < separate.WorkspaceLength, message);
        var position = Uniform(random, joined.CoordinateCount);
        var expected = new double[position.Length];
        var density = separate.Evaluate(position, expected);
        Assert.True(double.IsFinite(density), message);
        double[]? first = null;
        foreach (var workers in new[] { 1, 2, 3, 8 })
        {
            var gradient = new double[position.Length];
            var value = joined.Evaluate(position, gradient, workers, out _);
            // Each row adds terms near one, so a sum over them can nearly cancel but not its error.
            AssertClose(density, value, Math.Max(1, Math.Abs(density)), message);
            for (var i = 0; i < gradient.Length; i++)
            {
                AssertClose(expected[i], gradient[i], Math.Max(1, Math.Abs(expected[i])), $"{message}, coordinate {i}");
            }

            first ??= gradient;
            Assert.Equal(first, gradient);
        }

        CompiledModel Compile(bool separate)
        {
            var model = new Model();
            var nodes = new List<Expr>();
            var total = sum(model, node =>
            {
                nodes.Add(node);
                return node;
            });
            model.AddLogDensity(Sum(LogLogistic(total)));
            foreach (var node in nodes.Where(_ => separate))
            {
                model.AddLogDensity(0 * Sum(node));
            }

            return model.Compile();
        }
    }

    private static void AssertClose(double expected, double actual, double scale, string message = "") =>
        Assert.True(Math.Abs(actual - expected) <= Tolerance * scale, $"{message} Expected {expected:R} and got {actual:R}.");

    private static double[] Uniform(Philox random, int length) =>
        [.. Enumerable.Range(0, length).Select(_ => (2 * random.NextDouble()) - 1)];
}
