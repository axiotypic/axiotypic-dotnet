// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class VectorFunctionsTests
{
    [Fact]
    public void LogOnePlusGivesTheSameValuesInPlaceAcrossChunks()
    {
        var random = new Philox(6);
        var x = new double[600];
        for (var i = 0; i < x.Length; i++)
        {
            x[i] = Math.Pow(2, random.NextInt32(-60, 1)) * ((2 * random.NextDouble()) - 0.9);
        }

        x[0] = -1;
        x[1] = 0;
        var separate = new double[x.Length];
        VectorFunctions.LogOnePlus(x, separate);
        var inPlace = (double[])x.Clone();
        VectorFunctions.LogOnePlus(inPlace, inPlace);

        Assert.Equal(separate, inPlace);
        Assert.True(double.IsNaN(VectorFunctions.LogOnePlus(-1)) && double.IsNaN(separate[0]));
        Assert.Equal(0, separate[1]);
        for (var i = 2; i < x.Length; i++)
        {
            Assert.Equal(VectorFunctions.LogOnePlus(x[i]), separate[i], Math.Abs(separate[i]) * 1e-15);
        }
    }

    [Fact]
    public void SumOfExponentialsIsZeroForNoValuesAndExactAtTheShift()
    {
        Assert.Equal(0, VectorFunctions.SumOfExponentials(3, []));
        Assert.Equal(600, VectorFunctions.SumOfExponentials(-2, Enumerable.Repeat(-2.0, 600).ToArray()));
    }

    public static TheoryData<string> Kernels =>
        ["Logistic", "LogLogistic", "LogisticDerivative", "LogLogisticDerivative"];

    [Theory]
    [MemberData(nameof(Kernels))]
    public void ExtremeValuesDoNotMakeTheResultDependOnTheAddress(string kernel)
    {
        var random = new Philox(8);
        double[] extremes = [-1000, 1000, -709, 709, -740, double.NegativeInfinity, double.PositiveInfinity, double.NaN];

        // Lengths on both sides of the 256 values that the kernels take at a time.
        foreach (var length in new[] { 5, 256, 257, 600 })
        {
            foreach (var extreme in extremes)
            {
                var x = OrdinaryValues(random, length);
                x[random.NextInt32(0, length)] = extreme;
                var expected = Evaluate(kernel, x, 0);
                for (var offset = 1; offset < 8; offset++)
                {
                    var actual = Evaluate(kernel, x, offset);
                    Assert.True(expected.SequenceEqual(actual), $"Length {length}, extreme value {extreme}, offset {offset}.");
                }
            }
        }
    }

    [Fact]
    public void AnExtremeValueDoesNotMakeASumOfExponentialsDependOnTheDepthOfTheStack()
    {
        // One term is so much larger than the rest that the sum has its bits. The value before it is extreme, and
        // the depth decides whether the two share a hardware vector.
        var random = new Philox(10);
        for (var i = 1; i < 256; i++)
        {
            var x = new double[256];
            Array.Fill(x, 100);
            x[i - 1] = 1000;
            x[i] = 5 * ((2 * random.NextDouble()) - 1);
            var expected = Sum(x, 0);
            for (var depth = 1; depth < 4; depth++)
            {
                Assert.Equal(expected, Sum(x, depth));
            }
        }

        static double Sum(double[] x, int depth)
        {
            var sum = 0.0;
            AtStackDepth(depth, () => sum = VectorFunctions.SumOfExponentials(0.25, x));
            return sum;
        }
    }

    [Fact]
    public void DerivativesAndProbabilitiesStayAccurateFarInTheTail()
    {
        // Beyond 37, 1 + exp(-x) rounds to one, so each result is exp(-x), and log σ(-x) is -x. At 740 the
        // exponential has only a few bits, and at 1000 it is zero.
        double[] x = [0.5, 690, 701, 709, 720, 740, 1000, 2];
        var ones = Enumerable.Repeat(1.0, x.Length).ToArray();
        var negated = x.Select(value => -value).ToArray();
        var derivative = new double[x.Length];
        var logDerivative = new double[x.Length];
        var probability = new double[x.Length];
        var logProbability = new double[x.Length];
        VectorFunctions.AccumulateLogisticDerivative(derivative, ones, x);
        VectorFunctions.AccumulateLogLogisticDerivative(logDerivative, ones, x);
        VectorFunctions.Logistic(negated, probability);
        VectorFunctions.LogLogistic(negated, logProbability);
        for (var i = 1; i < 7; i++)
        {
            var expected = Math.Exp(-x[i]);
            Assert.Equal(expected, derivative[i], expected * 1e-15);
            Assert.Equal(expected, logDerivative[i], expected * 1e-15);
            Assert.Equal(expected, probability[i], expected * 1e-15);
            Assert.Equal(-x[i], logProbability[i]);
        }
    }

    [Fact]
    public void LogisticProbabilitiesAndWeightedLogSlopesStayAccurateAcrossChunks()
    {
        // An ordinary chunk, a chunk with extreme values and a short remainder.
        var logits = new double[515];
        var weights = new double[logits.Length];
        var probability = new double[logits.Length];
        var gradient = new double[logits.Length];
        for (var i = 0; i < logits.Length; i++)
        {
            logits[i] = ((i * 13 % 31) - 15) * 0.5;
            weights[i] = i % 2 == 0 ? 2 : -3;
            gradient[i] = 1;
        }

        logits[256] = -744;
        logits[511] = 744;
        logits[512] = -800;
        logits[514] = 800;
        weights[511] = 1e300;
        weights[514] = -1e300;
        gradient[511] = 0;
        gradient[514] = 0;

        VectorFunctions.Logistic(logits, probability);
        VectorFunctions.AccumulateLogLogisticDerivative(gradient, weights, logits);

        for (var i = 0; i < logits.Length; i++)
        {
            var x = logits[i];
            if (Math.Abs(x) < 10)
            {
                var expected = 1 / (1 + Math.Exp(-x));
                Assert.Equal(expected, probability[i], expected * 2e-15);
                Assert.Equal(1 + (weights[i] / (1 + Math.Exp(x))), gradient[i], 6e-15);
            }
        }

        Assert.Equal(Math.Exp(-744), probability[256]);
        Assert.Equal(1, probability[511]);
        Assert.Equal(0, probability[512]);
        Assert.Equal(1, probability[514]);
        Assert.Equal(3, gradient[256]);
        Assert.Equal(3, gradient[512]);
        // Split the exponent and the weight so neither intermediate underflows.
        var half = 1e150 * Math.Exp(-372);
        Assert.Equal(half * half, gradient[511], half * half * 4e-15);
        half = 1e150 * Math.Exp(-400);
        Assert.Equal(-half * half, gradient[514], half * half * 4e-15);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ASeedRepeatsAFitWithExtremeLogOddsAtAnyDepthOfTheStack()
    {
        // The predictors almost separate the outcomes, so the coefficients stay large. Some log odds are then beyond
        // 708 while others are near zero. One model alone may give the same draws by chance.
        var options = new NutsOptions(Seed: 5) { Chains = 1, Warmup = 40, Draws = 20, MaxDepth = 6, MaxDegreeOfParallelism = 1 };
        for (var data = 0; data < 3; data++)
        {
            var target = AlmostSeparable(data, 200);
            var expected = Draws(target, 0);
            for (var depth = 1; depth < 4; depth++)
            {
                Assert.True(expected.SequenceEqual(Draws(target, depth)), $"Data {data}, stack depth {depth}.");
            }
        }

        double[] Draws(CompiledModel target, int depth)
        {
            var draws = new double[options.Draws * target.CoordinateCount];
            AtStackDepth(depth, () => NutsSampler.Sample(target, options).CopyDrawsTo(
                new TensorSpan<double>(draws, [1, options.Draws, target.CoordinateCount])));
            return draws;
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void BlocksOfRowsWithExtremeLogOddsGiveTheSameBitsForAnyNumberOfWorkers()
    {
        var target = AlmostSeparable(1, 5000);
        Assert.True(target.RepaysWorkers);
        var random = new Philox(11);
        for (var i = 0; i < 100; i++)
        {
            // In the direction that made the data, few rows have a large term to hide a change in the last bit of another.
            var slope = 2 + (2 * random.NextDouble());
            double[] position = [random.NextDouble(), slope, -0.5 * slope];
            var expected = Bits(position, 1, 0);
            foreach (var workers in new[] { 1, 2, 4 })
            {
                for (var depth = 0; depth < 4; depth++)
                {
                    Assert.True(expected.SequenceEqual(Bits(position, workers, depth)),
                        $"Position {i}, {workers} workers, stack depth {depth}.");
                }
            }
        }

        // The density, then its gradient.
        long[] Bits(double[] position, int workers, int depth)
        {
            var gradient = new double[target.CoordinateCount];
            var density = 0.0;
            AtStackDepth(depth, () => density = target.Evaluate(position, gradient, workers, out _));

            // A rejected position gives the same bits every time, whatever the kernels do.
            Assert.True(double.IsFinite(density));
            return Array.ConvertAll([density, .. gradient], BitConverter.DoubleToInt64Bits);
        }
    }

    // A logistic model whose predictors almost separate the outcomes, so the coefficients stay large. Some log odds are
    // then beyond 708 while others are near zero.
    private static CompiledModel AlmostSeparable(int data, int rows)
    {
        var random = new Philox((ulong)data);
        var x = new double[rows];
        var z = new double[rows];
        var y = new int[rows];
        for (var i = 0; i < rows; i++)
        {
            x[i] = 300 * ((2 * random.NextDouble()) - 1);
            z[i] = 300 * ((2 * random.NextDouble()) - 1);
            y[i] = random.NextDouble() < 1 / (1 + Math.Exp((0.5 * z[i]) - x[i])) ? 1 : 0;
        }

        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Continuous<double>("z", z).Build();
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 5));
        model.Observe("y", new RegressionSpec(design, Response.Bernoulli<int>(y), Link.Logit), beta);
        return model.Compile();
    }

    private static double[] OrdinaryValues(Philox random, int length)
    {
        var x = new double[length];
        for (var i = 0; i < length; i++)
        {
            x[i] = 5 * ((2 * random.NextDouble()) - 1);
        }

        return x;
    }

    // Returns the bits of the results, because NaN and the sign of zero count too. The offset from a 64-byte
    // boundary is in values. It moves the arguments and results, and the kernel's scratch on the stack.
    private static long[] Evaluate(string kernel, double[] x, int offset)
    {
        // A pinned array keeps its address.
        var length = x.Length;
        var memory = GC.AllocateArray<double>(2 * (length + 16), pinned: true);
        var address = Marshal.UnsafeAddrOfPinnedArrayElement(memory, 0);
        var first = (int)((64 - (address % 64)) % 64 / sizeof(double)) + offset;
        var stride = (length + 15) / 8 * 8;
        x.CopyTo(memory, first);
        AtStackDepth(offset, () =>
        {
            ReadOnlySpan<double> input = memory.AsSpan(first, length);
            var output = memory.AsSpan(first + stride, length);
            var upstream = new double[length];
            Array.Fill(upstream, 0.7);
            switch (kernel)
            {
                case "Logistic":
                    VectorFunctions.Logistic(input, output);
                    break;
                case "LogLogistic":
                    VectorFunctions.LogLogistic(input, output);
                    break;
                case "LogisticDerivative":
                    VectorFunctions.AccumulateLogisticDerivative(output, upstream, input);
                    break;
                case "LogLogisticDerivative":
                    VectorFunctions.AccumulateLogLogisticDerivative(output, upstream, input);
                    break;
                default:
                    throw new ArgumentException("Unknown kernel.", nameof(kernel));
            }
        });
        return Array.ConvertAll(memory[(first + stride)..(first + stride + length)], BitConverter.DoubleToInt64Bits);
    }

    // Moves the stack of the action by 16 bytes, the alignment of the stack, for each step of depth.
    private static void AtStackDepth(int depth, Action action)
    {
        Span<double> space = stackalloc double[(2 * depth) + 2];
        space.Fill(depth);
        action();
        Assert.Equal(depth, space[^1]);
    }
}
