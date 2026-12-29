// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed class CorrelationPriorTests
{
    [Theory]
    [InlineData(2, 1)]
    [InlineData(3, 0.5)]
    [InlineData(4, 2)]
    [InlineData(8, 4)]
    public void NormalizedFactorDensityAndJacobianMatchTheTransformedPrior(int order, double eta)
    {
        var model = new Model();
        var omega = model.CorrelationMatrix("omega", order, CorrelationPrior.Lkj(eta));
        Assert.Equal(order, omega.Order);
        var compiled = model.Compile();
        var t = Enumerable.Range(0, order * (order - 1) / 2).Select(i => Math.Cos(i) * 2).ToArray();
        var gradient = new double[t.Length];
        var target = compiled.Evaluate(t, gradient);

        // Direct density in the strict lower triangle of L, plus the triangular
        // Jacobian of t -> L. Shapes here are integers or half-integers.
        var k = 0;
        var expected = 0d;
        for (var i = 1; i < order; i++)
        {
            var diagonal = 1d;
            for (var j = 0; j < i; j++)
            {
                var shape = eta + 0.5 * (order - j - 2);
                var c = Math.Tanh(0.5 * t[k]);
                var derivative = 0.5 * (1 - c * c);
                expected += Math.Log(diagonal * derivative / BetaHalf(shape));
                diagonal *= Math.Sqrt(1 - c * c);
                Assert.Equal(-shape * c, gradient[k++], 12);
            }

            expected += (order - i + 2 * eta - 3) * Math.Log(diagonal);
        }

        Assert.Equal(expected, target, 10);
    }

    private static double BetaHalf(double x) => x switch
    {
        0.5 => Math.PI,
        1 => 2,
        _ => (x - 1) / (x - 0.5) * BetaHalf(x - 1),
    };

    [Fact]
    public void PackedOrdinaryCorrelationsParticipateInTheReversePass()
    {
        var model = new Model();
        var omega = model.CorrelationMatrix("omega", 3, CorrelationPrior.Lkj(2));
        var prior = model.Compile();
        model.AddLogDensity(Functions.Sum(omega.Correlations) + omega.Cholesky[2, 2]);
        var joint = model.Compile();
        double[] q = [Math.Log(4), -Math.Log(9), Math.Log(4)];
        var gradient = new double[3];

        // docs/lkj-reference.fsx calculates this value.
        var priorDensity = prior.Evaluate(q, gradient);
        Assert.Equal(-7.257344960464805, priorDensity, 12);
        Assert.Equal(0.6 - 0.8 - 0.192 + 0.48, joint.Evaluate(q, gradient) - priorDensity, 12);
        GraphTests.CheckGradient(joint, q, 1e-8);
    }

    [Fact]
    public void ExtremeLogitsAndSmallPositiveShapesStayFinite()
    {
        foreach (var shape in new[] { 0.001, 0.5, 1, 2, 1e10 })
        {
            var model = new Model();
            model.CorrelationMatrix("omega", 2, CorrelationPrior.Lkj(shape));
            var density = model.Compile();
            var gradient = new double[1];
            var peak = density.Evaluate([0], gradient);
            foreach (var t in new[] { -1000d, 0, 1000 })
            {
                // The density is that of tanh(t / 2), so it falls as cosh(t / 2) to the power of -2 * shape. At 1,000,
                // the logarithm of the hyperbolic cosine is t / 2 - log(2) to the last bit.
                var drop = t == 0 ? 0 : 2 * shape * (500 - Math.Log(2));
                Assert.InRange(Math.Abs(peak - density.Evaluate([t], gradient) - drop), 0, 1e-12 * (1 + drop));
                Assert.Equal(-shape * Math.Tanh(0.5 * t), gradient[0]);
            }
        }

        // The derivative at independence is zero even when 2 * eta would overflow.
        var concentrated = new Model();
        concentrated.CorrelationMatrix("rho", 2, CorrelationPrior.Lkj(double.MaxValue));
        var derivative = new double[1];
        Assert.True(double.IsFinite(concentrated.Compile().Evaluate([0], derivative)));
        Assert.Equal(0, derivative[0]);

        foreach (var shape in new[] { 0d, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => CorrelationPrior.Lkj(shape));
            Assert.Throws<ArgumentOutOfRangeException>(() => new HalfNormal(shape));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => new Model().CorrelationMatrix("a", 1, CorrelationPrior.Lkj(1)));
    }

    [Fact]
    public void PriorDrawsHaveTheThreeLkjMarginalsAndReplayExactly()
    {
        var token = TestContext.Current.CancellationToken;
        var model = new Model();
        model.CorrelationMatrix("omega", 3, CorrelationPrior.Lkj(2));
        const int Count = 10000;
        var sampled = model.SamplePrior(Count, 12345, token)["omega"];
        var replay = model.SamplePrior(Count, 12345, token)["omega"];
        // LKJ(2) in dimension 3. Four standard errors for the mean and second moment, per pair.
        for (var k = 0; k < 3; k++)
        {
            var values = sampled.Draws(k);
            Assert.Equal(values, replay.Draws(k));
            Assert.InRange(Math.Abs(values.Average()), 0, 4 * Math.Sqrt(1d / (6 * Count)));
            Assert.InRange(Math.Abs(values.Average(x => x * x) - 1d / 6), 0,
                4 * Math.Sqrt((1d / 16 - 1d / 36) / Count));
        }
    }
}
