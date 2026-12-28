// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Numerics;

/// <summary>
/// The lane kernels of least-squares refinement and evaluation must give the bits of one compensated sum per
/// row or column, on every vector width and for any number of rows and columns.
/// </summary>
public sealed class LeastSquaresLanesTests
{
    public static TheoryData<int, int, int> Shapes()
    {
        var data = new TheoryData<int, int, int>();
        foreach (var rows in new[] { 1, 2, 3, 4, 5, 7, 8, 9, 17 })
        {
            foreach (var columns in new[] { 1, 2, 3, 4, 5, 6, 13 })
            {
                foreach (var style in new[] { 0, 1, 2, 3 })
                {
                    data.Add(rows, columns, style);
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void GradientMatchesOneCompensatedSumPerColumn(int rows, int columns, int style)
    {
        var (design, response, weights) = Inputs(rows, columns, style);
        var expected = ReferenceGradient(design, columns, response, weights);

        var count = LeastSquaresLanes.Count;
        var width = (columns + count - 1) / count * count;
        var sums = new double[width];
        var corrections = new double[width];
        var entries = new double[width];
        var done = LeastSquaresLanes.AddGradients(design, columns, response, weights, sums, corrections, entries);
        Assert.Equal(count == 1 ? 0 : rows / count * count, done);
        for (var i = done; i < rows; i++)
        {
            var row = design.AsSpan(i * columns, columns);
            var residual = Residual(response[i], row, weights);
            var high = residual.GetSum();
            residual.Add(-high);
            LeastSquaresLanes.AddGradient(row, high, residual.GetSum(), sums, corrections, entries);
        }

        for (var j = 0; j < columns; j++)
        {
            AssertBits(expected[j], sums[j] + corrections[j], $"column {j}");
        }
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void EvaluationMatchesOneCompensatedSumPerRow(int rows, int columns, int style)
    {
        var (design, response, weights) = Inputs(rows, columns, style);
        const double Origin = 0.375;
        const double Mean = -1.25;
        var fitted = new double[rows];
        var residuals = new double[rows];
        var models = new double[rows];
        var done = LeastSquaresLanes.Evaluate(design, columns, weights, response, Origin, Mean, fitted, residuals,
            models);
        var count = LeastSquaresLanes.Count;
        Assert.Equal(count == 1 ? 0 : rows / count * count, done);
        for (var i = 0; i < done; i++)
        {
            var sum = Residual(0, design.AsSpan(i * columns, columns), weights);
            var residual = sum;
            residual.Add(response[i]);
            var model = sum;
            model.Add(Mean);
            sum.Add(-Origin);
            AssertBits(-sum.GetSum(), fitted[i], $"fitted {i}");
            AssertBits(residual.GetSum(), residuals[i], $"residual {i}");
            AssertBits(-model.GetSum(), models[i], $"model {i}");
        }
    }

    // Style 0: ordinary values. 1: zeros of both signs and subnormal values. 2: terms that cancel.
    // 3: terms that overflow. A sum is then infinite or NaN, which the kernels do not distinguish.
    private static (double[] Design, double[] Response, double[] Weights) Inputs(int rows, int columns, int style)
    {
        var rng = new Pcg64Dxsm((ulong)(rows * 1000 + columns * 10 + style));
        var design = new double[rows * columns];
        var response = new double[rows];
        var weights = new double[columns];
        for (var j = 0; j < columns; j++)
        {
            weights[j] = Value(rng, style);
        }

        for (var i = 0; i < rows; i++)
        {
            response[i] = Value(rng, style);
            for (var j = 0; j < columns; j++)
            {
                design[i * columns + j] = Value(rng, style);
            }
        }

        if (style == 2)
        {
            // Make each response nearly the fitted value.
            for (var i = 0; i < rows; i++)
            {
                double sum = 0;
                for (var j = 0; j < columns; j++)
                {
                    sum += design[i * columns + j] * weights[j];
                }

                response[i] = sum * (1 + (i % 3 - 1) * Math.ScaleB(1, -50));
            }
        }

        return (design, response, weights);
    }

    private static double Value(Pcg64Dxsm rng, int style)
    {
        var value = 2 * rng.NextDouble() - 1;
        return style switch
        {
            1 => rng.NextInt32(4) switch
            {
                0 => 0.0,
                1 => -0.0,
                2 => value * Math.ScaleB(1, -1060),
                _ => value,
            },
            3 => value * Math.ScaleB(1, rng.NextInt32(2) == 0 ? 1023 : 0),
            _ => value,
        };
    }

    // The residual of LeastSquares: the value, then zero, less each product and its rounding error.
    private static FloatingPointSummation<double> Residual(double value, ReadOnlySpan<double> row,
        ReadOnlySpan<double> weights)
    {
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        sum.Add(value);
        sum.Add(0);
        for (var j = 0; j < row.Length; j++)
        {
            var product = row[j] * weights[j];
            sum.Add(-product);
            sum.Add(Math.FusedMultiplyAdd(-row[j], weights[j], product));
        }

        return sum;
    }

    private static double[] ReferenceGradient(double[] design, int columns, double[] response, double[] weights)
    {
        var gradient = new FloatingPointSummation<double>[columns];
        for (var j = 0; j < columns; j++)
        {
            gradient[j] = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        }

        for (var i = 0; i < response.Length; i++)
        {
            var row = design.AsSpan(i * columns, columns);
            var residual = Residual(response[i], row, weights);
            var high = residual.GetSum();
            residual.Add(-high);
            var low = residual.GetSum();
            for (var j = 0; j < columns; j++)
            {
                var product = row[j] * high;
                gradient[j].Add(product);
                gradient[j].Add(Math.FusedMultiplyAdd(row[j], high, -product));
                gradient[j].Add(row[j] * low);
            }
        }

        return Array.ConvertAll(gradient, static sum => sum.GetSum());
    }

    private static void AssertBits(double expected, double actual, string context)
        => Assert.True(BitConverter.DoubleToInt64Bits(expected) == BitConverter.DoubleToInt64Bits(actual)
            || (!double.IsFinite(expected) && !double.IsFinite(actual)),
            $"{context}: expected {expected:R}, actual {actual:R}.");
}
