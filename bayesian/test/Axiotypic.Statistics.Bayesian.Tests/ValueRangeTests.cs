// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public sealed class ValueRangeTests
{
    [Fact]
    public void ReportsIncludeFiniteEndpointsAndCannotBeEmpty()
    {
        Assert.Equal(default, ValueRange.Exactly(0));
        Assert.Equal(new ValueRange(1, 1), new ValueRange(1));
        Assert.True(ValueRange.Above(1).Contains(1));
        Assert.True(ValueRange.Below(1).Contains(-2));
        Assert.False(ValueRange.Below(1).Contains(double.NegativeInfinity));
        Assert.False(ValueRange.Above(1).Contains(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => ValueRange.Exactly(double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => ValueRange.Above(double.NegativeInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => ValueRange.Below(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ValueRange(2, 1));

        var model = new Model();
        var rate = model.FreeParameter("rate");
        var law = new Exponential(rate);
        Assert.Throws<ArgumentException>(() => model.Observe("t", law, [ValueRange.Below(0)]));
        Assert.Throws<ArgumentException>(() => model.Observe("t", new Gamma(2, rate), [ValueRange.Above(1)]));
        Assert.Throws<ArgumentException>(() => model.Observe("t", law, [new ValueRange(-1), ValueRange.Above(1)]));
        model.Observe("t", law, [ValueRange.Above(-1)]);
        Assert.Equal([0, 0], Density.Evaluate(model, 2));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.PositiveInfinity)]
    public void AnInvalidLimitNamesTheArgumentOfItsFactory(double limit)
    {
        Assert.Throws<ArgumentOutOfRangeException>("lower", () => ValueRange.Above(limit));
        Assert.Throws<ArgumentOutOfRangeException>("upper", () => ValueRange.Below(limit));
        Assert.Throws<ArgumentOutOfRangeException>("value", () => ValueRange.Exactly(limit));
        Assert.Throws<ArgumentOutOfRangeException>("value", () => new ValueRange(limit));
    }

    [Theory]
    [InlineData(double.NaN, 1, "lower")]
    [InlineData(double.PositiveInfinity, double.PositiveInfinity, "lower")]
    [InlineData(double.NaN, double.NaN, "lower")]
    [InlineData(1, double.NaN, "upper")]
    [InlineData(2, 1, "upper")]
    [InlineData(1, double.NegativeInfinity, "upper")]
    [InlineData(double.NegativeInfinity, double.NegativeInfinity, "upper")]
    [InlineData(double.NegativeInfinity, double.PositiveInfinity, "upper")]
    public void AnInvalidPairNamesTheLimitAtFault(double lower, double upper, string name) =>
        Assert.Throws<ArgumentOutOfRangeException>(name, () => new ValueRange(lower, upper));

    [Theory]
    [InlineData(0)]
    [InlineData(double.Epsilon)]
    [InlineData(double.MaxValue)]
    [InlineData(double.MinValue)]
    public void EveryFiniteLimitCanHaveAnOpenEnd(double limit)
    {
        var above = ValueRange.Above(limit);
        Assert.Equal((limit, double.PositiveInfinity), (above.Lower, above.Upper));
        Assert.Equal(new ValueRange(limit, double.PositiveInfinity), above);
        var below = ValueRange.Below(limit);
        Assert.Equal((double.NegativeInfinity, limit), (below.Lower, below.Upper));
        Assert.Equal(new ValueRange(double.NegativeInfinity, limit), below);
        var exact = new ValueRange(limit, limit);
        Assert.Equal((limit, limit), (exact.Lower, exact.Upper));
    }

    [Fact]
    public void EachCensoredTimeAddsExposureWithoutAnEvent()
    {
        var model = new Model();
        var rate = model.Parameter("rate", new Gamma(2, 1));
        ValueRange[] times = [new(0.5), ValueRange.Above(2), new(1.25), ValueRange.Above(2)];
        model.Observe("time", new Exponential(rate), times);
        times[1] = new ValueRange(2);
        CheckGamma(model, 4, 6.75);
    }

    internal static void CheckGamma(Model model, double shape, double rate)
    {
        // On the log scale the Jacobian adds one power of the rate. Subtract the value at log(rate) = 0.
        var origin = Density.Evaluate(model, 0)[0];
        foreach (var x in new[] { -4.0, -0.8, 0, 0.6, 2 })
        {
            var actual = Density.Evaluate(model, x);
            Assert.Equal((shape * x) - (rate * (Math.Exp(x) - 1)), actual[0] - origin, 1e-12);
            Assert.Equal(shape - (rate * Math.Exp(x)), actual[1], 1e-12);
        }
    }

    // mpmath 1.4.1, 80 digits. Convert the input doubles exactly, then take logs for lognormal limits.
    // Subtract erfc tails on the nearer side. Divide phi(a)-phi(b) and a phi(a)-b phi(b) by the mass.
    // Allow 2e-12 absolute error in logs and 2e-12 times max(1, |slope|) in derivatives.
    [Theory]
    [InlineData(false, double.NegativeInfinity, -40, -804.6084420137538, -40.02496884720726, 1600.9987538882906)]
    [InlineData(true, 0.0, 4.248354255291589e-18, -804.6084420137538, -40.02496884720726, 1600.9987538882906)]
    [InlineData(false, -40, -39.999999, -814.7344290936272, -39.99999949999667, 1598.9999599997338)]
    [InlineData(true, 4.248354255291589e-18, 4.248358503647958e-18, -814.7344290935984, -39.99999949999667, 1598.9999599997338)]
    [InlineData(false, -10, -9, -43.628216632280825, -9.108456288012409, 81.97542475645442)]
    [InlineData(true, 4.5399929762484854e-05, 0.00012340980408667956, -43.628216632280825, -9.108456288012409, 81.97542475645442)]
    [InlineData(false, -1e-06, 0, -14.734449091169113, -4.999999999999583e-07, -0.9999999999996667)]
    [InlineData(true, 0.9999990000005, 1.0, -14.734449091184976, -4.999999999920277e-07, -0.9999999999996667)]
    [InlineData(false, 0, 1e-06, -14.734449091169113, 4.999999999999583e-07, -0.9999999999996667)]
    [InlineData(true, 1.0, 1.0000010000005, -14.734449091207097, 4.999999999809668e-07, -0.9999999999996667)]
    [InlineData(false, -1, 2, -0.2001662943244626, 0.22963717909132897, -0.427504226767443)]
    [InlineData(true, 0.36787944117144233, 7.38905609893065, -0.2001662943244626, 0.229637179091329, -0.427504226767443)]
    [InlineData(false, 10, 11, -53.23131022558312, 10.09806837493302, 100.98040567672473)]
    [InlineData(true, 22026.465794806718, 59874.14171519782, -53.23131022558312, 10.09806837493302, 100.98040567672473)]
    [InlineData(false, 39.999999, 40, -814.7344290936272, 39.99999949999667, 1598.9999599997338)]
    [InlineData(true, 2.3538503145187142e+17, 2.3538526683702e+17, -814.7344290935174, 39.99999949999667, 1598.9999599997338)]
    [InlineData(false, 40, double.PositiveInfinity, -804.6084420137538, 40.02496884720726, 1600.9987538882906)]
    [InlineData(true, 2.3538526683702e+17, double.PositiveInfinity, -804.6084420137538, 40.02496884720726, 1600.9987538882906)]
    public void NormalMassAndBothSlopesMatchHighPrecisionTails(bool logNormal, double lower, double upper,
        double log, double location, double scale)
    {
        var model = new Model();
        var m = model.FreeParameter("m");
        var s = model.FreeParameter("s");
        RealDistribution law = logNormal ? new LogNormal(m, s) : new Normal(m, s);
        model.Observe("y", law, [new ValueRange(lower, upper)]);
        var actual = Density.Evaluate(model, 0, 1);
        Assert.Equal(log, actual[0], 2e-12);
        Assert.Equal(location, actual[1], 2e-12 * Math.Max(1, Math.Abs(location)));
        Assert.Equal(scale, actual[2], 2e-12 * Math.Max(1, Math.Abs(scale)));
    }

    [Fact]
    public void FiniteIntervalsFarFromTheMeanKeepBothNormalSlopes()
    {
        // Bound both scores by the endpoint values. In the last interval Z² overflows but Z² / scale fits.
        foreach (var (a, b, s) in new[] { (1e9, 1e9 + 1, 1d), (1e7, 1e7 + 1e-8, 1d), (1.5e155, 1.6e155, 10d) })
        {
            foreach (var sign in new[] { -1, 1 })
            {
                var model = new Model();
                var mean = model.FreeParameter("mean");
                var scale = model.FreeParameter("scale");
                var range = sign > 0 ? new ValueRange(a, b) : new ValueRange(-b, -a);
                model.Observe("y", new Normal(mean, scale), [range]);
                var actual = Density.Evaluate(model, 0, s);
                Assert.True(double.IsFinite(actual[0]));
                var left = a / s;
                var right = b / s;
                Assert.InRange(sign * actual[1], left / s * (1 - 2e-12), right / s * (1 + 2e-12));
                Assert.InRange(actual[2], ((left / s * left) - (1 / s)) * (1 - 2e-12),
                    ((right / s * right) - (1 / s)) * (1 + 2e-12));
            }
        }
    }

    [Fact]
    public void TheSmallestPositiveIntervalKeepsItsLogProbability()
    {
        var model = new Model();
        var scale = model.FreeParameter("scale");
        model.Observe("y", new Normal(0, scale), [new ValueRange(0, double.Epsilon)]);
        var actual = Density.Evaluate(model, 2);
        Assert.Equal(Math.Log(double.Epsilon) - Math.Log(2 * Math.Sqrt(2 * Math.PI)), actual[0], 2e-12);
        Assert.Equal(-0.5, actual[1]);
    }

    [Fact]
    public void ARangeUsesOnlyTheOverlapWithTheSupport()
    {
        var model = new Model();
        var scale = model.FreeParameter("s");
        model.AddLogDensity(Functions.Sum(new HalfNormal(scale).LogLikelihoods([ValueRange.Below(1), new ValueRange(0)])));
        model.Observe("x", new Uniform(0, 4), [new ValueRange(1), new ValueRange(3, 7), ValueRange.Below(2)]);
        var actual = Density.Evaluate(model, 1);
        // At unit scale P(|Z| <= 1) = erf(1/sqrt(2)). The half-normal density at zero is sqrt(2/pi).
        Assert.Equal(Math.Log(0.6826894921370859 * Math.Sqrt(2 / Math.PI) / 32), actual[0], 1e-13);
        Assert.Equal(-1 - (Math.Sqrt(2 / Math.PI) * Math.Exp(-0.5) / 0.6826894921370859), actual[1], 1e-13);
    }
}
