// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Distributions;

public sealed class WeibullDistributionTests
{
    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.PositiveInfinity)]
    public void ParametersMustBePositiveAndFinite(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>("shape", () => new WeibullDistribution(value, 2));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => new WeibullDistribution(2, value));
    }

    [Theory]
    [InlineData(0.5, double.PositiveInfinity)]
    [InlineData(1.0, 0.5)]
    [InlineData(2.0, 0.0)]
    public void TheDensityAtZeroDependsOnTheShape(double shape, double density)
    {
        var lifetime = new WeibullDistribution(shape, scale: 2);
        Assert.Equal(shape, lifetime.Shape);
        Assert.Equal(2, lifetime.Scale);
        Assert.Equal(0, lifetime.Density(-double.Epsilon));
        Assert.Equal(double.NegativeInfinity, lifetime.LogDensity(-double.Epsilon));
        Assert.Equal(density, lifetime.Density(0));
        Assert.Equal(Math.Log(density), lifetime.LogDensity(-0.0));

        foreach (var x in new[] { -1.0, 0.0 })
        {
            Assert.Equal(0, lifetime.CumulativeProbability(x));
            Assert.Equal(1, lifetime.UpperProbability(x));
        }
    }

    [Fact]
    public void AShapeOfOneGivesAnExponentialWait()
    {
        var lifetime = new WeibullDistribution(shape: 1, scale: 2);
        var wait = new ExponentialDistribution(rate: 0.5);
        Assert.Equal(wait.Mean, lifetime.Mean);
        Assert.Equal(wait.StandardDeviation, lifetime.StandardDeviation);
        Assert.Equal(wait.Variance, lifetime.Variance);

        foreach (var x in new[] { 0.0, 1e-300, 0.25, 2, 1200 })
        {
            AssertRelative(wait.Density(x), lifetime.Density(x));
            AssertRelative(wait.LogDensity(x), lifetime.LogDensity(x));
            AssertRelative(wait.CumulativeProbability(x), lifetime.CumulativeProbability(x));
            AssertRelative(wait.UpperProbability(x), lifetime.UpperProbability(x));
        }

        foreach (var p in new[] { 1e-300, 0.25, 0.5, 0.9 })
        {
            AssertRelative(wait.Quantile(p), lifetime.Quantile(p));
            AssertRelative(wait.UpperQuantile(p), lifetime.UpperQuantile(p));
        }
    }

    [Theory]
    [InlineData(double.Epsilon)]
    [InlineData(0.5)]
    [InlineData(2.0)]
    [InlineData(1e12)]
    [InlineData(double.MaxValue)]
    public void SurvivalAtTheScaleIsIndependentOfShape(double shape)
    {
        var lifetime = new WeibullDistribution(shape, scale: 3);
        Assert.Equal(Math.Exp(-1), lifetime.UpperProbability(3));
        AssertRelative(3 * Math.Pow(Math.Log(2), 1 / shape), lifetime.Quantile(0.5));
    }

    [Fact]
    public void TheSameSeedReplaysTheLifetimes()
    {
        var lifetime = new WeibullDistribution(shape: 2, scale: 10);
        var sample = lifetime.Sample(100, new Philox(seed: 42));
        var replay = new Philox(seed: 42);
        foreach (var value in sample)
        {
            Assert.True(value > 0 && double.IsFinite(value), $"Seed 42 gave {value:R}.");
            Assert.Equal(lifetime.Quantile(replay.NextOpenDouble()), value);
        }
    }

    // Calculated on 2026-12-30 with mpmath 1.4.1 (BSD 3-Clause), at 700 digits from the exact double inputs.
    // Cross-checked ordinary cases with SciPy 1.18.1 (BSD 3-Clause), stats.weibull_min(k, loc=0, scale=s).
    // Allow 2e-14 relative for elementary functions and 2e-12 when exponentiating logs of order 1000 or
    // differencing log gamma values. An error in the density is an absolute error in its logarithm.
    [Theory]
    [InlineData(0.65, 4, 0.3, 0.3341469785461771, -1.0961743272739979, 0.16946944371420106, 0.830530556285799)]
    [InlineData(2.5, 3, 1.2, 0.1905290619790244, -1.6579505397305754, 0.09624130553634185, 0.9037586944636582)]
    [InlineData(1.75, 2, 37, 1.670362425549878e-71, -162.97050097840693, 1, 2.1400497163981653e-72)]
    [InlineData(1.5, 2, 1e-180, 5.303300858899106e-91, -207.86691403219587, 3.5355339059327376e-271, 1)]
    [InlineData(0.25, 1e200, 1e-200, 2.5e99, 228.87221493828469, 1e-100, 1)]
    [InlineData(0.5, 1e-250, 1e-244, 2.5379794487748854e-188, -431.9546292110306, 1, 0)]
    public void DensityAndBothTailsMatchTheReference(
        double shape, double scale, double x, double density, double logDensity, double lower, double upper)
    {
        var lifetime = new WeibullDistribution(shape, scale);
        var tolerance = Math.Abs(logDensity) > 100 ? 2e-12 : 2e-14;
        AssertRelative(density, lifetime.Density(x), tolerance);
        Assert.Equal(logDensity, lifetime.LogDensity(x), tolerance * (1 + Math.Abs(logDensity)));
        AssertRelative(lower, lifetime.CumulativeProbability(x), tolerance);
        AssertRelative(upper, lifetime.UpperProbability(x), tolerance);
    }

    [Fact]
    public void AValueOneStepAboveTheScaleKeepsItsSurvivalProbability()
    {
        var lifetime = new WeibullDistribution(shape: 1e16, scale: 3);
        var next = Math.BitIncrement(lifetime.Scale);
        const double Survival = 0.012348110931955422;

        AssertRelative(180869044958708.47, lifetime.Density(next));
        AssertRelative(32.828794376820355, lifetime.LogDensity(next));
        AssertRelative(0.9876518890680446, lifetime.CumulativeProbability(next));
        AssertRelative(Survival, lifetime.UpperProbability(next));
        Assert.Equal(next, lifetime.UpperQuantile(Survival));
    }

    [Fact]
    public void TheLogDensityCanRemainFiniteWhenTheDensityIsOutOfRange()
    {
        var lifetime = new WeibullDistribution(shape: 2, scale: 1);
        Assert.Equal(0, lifetime.Density(40));
        AssertRelative(Math.Log(80) - 1600, lifetime.LogDensity(40));

        var brief = new WeibullDistribution(shape: 1, scale: double.Epsilon);
        Assert.Equal(double.PositiveInfinity, brief.Density(0));
        Assert.Equal(-Math.Log(double.Epsilon), brief.LogDensity(0));
    }

    [Fact]
    public void TheSpreadCanStayInRangeWhenTheVarianceCannot()
    {
        var narrow = new WeibullDistribution(shape: 16, scale: 7 * double.Epsilon);
        Assert.Equal(0, narrow.Variance);
        Assert.Equal(double.Epsilon, narrow.StandardDeviation);

        var wide = new WeibullDistribution(shape: double.Epsilon, scale: 1);
        Assert.Equal(double.PositiveInfinity, wide.Mean);
        Assert.Equal(double.PositiveInfinity, wide.StandardDeviation);
        Assert.Equal(double.PositiveInfinity, wide.Variance);
    }

    [Theory]
    [InlineData(0.65, 4, 0.05, 0.04145126864425542, 21.634234207876858)]
    [InlineData(2.5, 3, 0.9, 4.188008266110857, 1.2195297794185949)]
    [InlineData(1.75, 2, 1e-300, 7.45518744062988e-172, 83.85100052395447)]
    [InlineData(2, 4, double.Epsilon, 8.89103499794031e-162, 109.13771644460085)]
    [InlineData(1e12, 3, 1e-100, 2.9999999993092246, 3.0000000000163176)]
    [InlineData(0.5, 1e300, 1e-200, 1e-100, 2.120759244191359e305)]
    [InlineData(0.005, 1e-200, 1e-30, 0, 7.36866281275772e167)]
    [InlineData(1e-16, 2, 0.36787944117144233, 0, 1.4266066153119021)]
    public void BothQuantilesMatchTheReference(double shape, double scale, double p, double lower, double upper)
    {
        var lifetime = new WeibullDistribution(shape, scale);
        var tolerance = p < 1e-20 ? 2e-12 : 2e-14;
        AssertRelative(lower, lifetime.Quantile(p), tolerance);
        AssertRelative(upper, lifetime.UpperQuantile(p), tolerance);
    }

    [Theory]
    [InlineData(0.65, 4, 5.46509873788805, 75.9597643356752, 8.71548990795556)]
    [InlineData(2.5, 3, 2.6617914525092257, 1.29732020217101, 1.1389996497677293)]
    [InlineData(15.99, 5, 4.8378097938545865, 0.13844898798790137, 0.3720873391932348)]
    [InlineData(16, 5, 4.837900337997625, 0.13828781584500857, 0.3718706977499149)]
    [InlineData(1e4, 1.5, 1.4999134324847436, 3.7001337216350346e-8, 0.00019235731651369632)]
    [InlineData(1e12, 3, 2.9999999999982685, 1.480440660159531e-23, 3.847649490480559e-12)]
    [InlineData(1e200, 1e200, 1e200, 1.6449340668482264, 1.282549830161864)]
    [InlineData(0.005, 1e-300, 7.886578673647731e74, 6.40345228466207e268, 2.530504353812115e134)]
    public void MomentsMatchTheReference(double shape, double scale, double mean, double variance, double deviation)
    {
        var lifetime = new WeibullDistribution(shape, scale);
        var tolerance = shape >= 16 ? 2e-14 : 2e-12;
        AssertRelative(mean, lifetime.Mean, tolerance);
        AssertRelative(variance, lifetime.Variance, tolerance);
        AssertRelative(deviation, lifetime.StandardDeviation, tolerance);
    }

    private static void AssertRelative(double expected, double actual, double tolerance = 2e-14)
    {
        Assert.Equal(expected, actual, tolerance * Math.Abs(expected));
    }
}
