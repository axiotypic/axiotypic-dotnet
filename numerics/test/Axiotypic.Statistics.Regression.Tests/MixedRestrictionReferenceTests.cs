// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Tests of mixed models whose predictor is far from zero, so that the terms of a contrast cancel.</summary>
/// <remarks>
/// Six schools, two in each of three arms, are measured at up to four times. Neither the origin nor the unit of time changes
/// a comparison of the arms. The expected values come from mpmath with 50 significant digits. It has the times 0 to 3 and
/// the whole covariance matrix of the 19 scores, and follows the definitions of both methods. The restricted likelihood has
/// its maximum at a residual variance of 1.63 and a school variance of 0.00117.
/// </remarks>
public sealed class MixedRestrictionReferenceTests
{
    private static readonly int[] s_schools = [0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 3, 3, 4, 4, 4, 5, 5, 5, 5];
    private static readonly int[] s_times = [0, 2, 3, 0, 1, 2, 3, 1, 2, 3, 1, 3, 0, 1, 3, 0, 1, 2, 3];
    private static readonly double[] s_scores = [5, 4, 2, 4, 3, 5, 7, 5, 5, 5, 4, 3, 8, 8, 7, 8, 7, 8, 5];

    // The first is the time of the reference values. Then come years, and Unix seconds one hour, one minute and one second apart.
    public static TheoryData<double, double> Units => new() { { 0, 1 }, { 2021, 1 }, { 1.75e9, 3600 }, { 1.75e9, 60 }, { 1.75e9, 1 } };

    [Theory]
    [MemberData(nameof(Units))]
    public void ComparisonsOfArmsDoNotDependOnTheUnitsOfTime(double origin, double step)
    {
        var fit = Fit(s_scores, origin, step);
        var tolerance = Tolerance(origin, step);
        double[][] expected =
        [
            [-1.0625527157671425, 0.40868490239388623, 2.3042354265950667, 0.41662211043206170, 2.6096211416317322],
            [-0.8386075059609134, 0.45306485111224446, 3.4313167534747158, 0.46197863815799449, 3.8408864264603033],
            [1.9011602217280559, 0.41272974406950950, 2.3830718824593113, 0.42192932113664369, 2.6966866541686417],
        ];
        var all = AgainstMean(fit.Schema);
        var joint = fit.Estimate(all);
        for (var arm = 0; arm < 3; arm++)
        {
            var hypothesis = Contrast.Linear(fit.Schema, all.RowSpan(arm)).EqualTo();
            var test = fit.TTest(hypothesis);
            var adjusted = fit.KenwardRoger.TTest(hypothesis);
            Close(expected[arm], [test.Estimate, test.StandardError, test.DegreesOfFreedom, adjusted.StandardError, adjusted.DegreesOfFreedom], tolerance);
            Close([test.Estimate, test.StandardError, test.DegreesOfFreedom], [joint[arm].Estimate, joint[arm].StandardError, joint[arm].DegreesOfFreedom], tolerance);
            Close([test.StandardError * test.StandardError], [joint.Covariance[arm, arm]], tolerance);
        }
    }

    [Theory]
    [MemberData(nameof(Units))]
    public void AnyTwoArmsAgainstTheMeanGiveTheSameJointTest(double origin, double step)
    {
        // Two of the three rows give the third, so each pair is the same hypothesis. Only the Satterthwaite degrees of
        // freedom depend on the pair, because the method splits its rows into uncorrelated parts.
        var fit = Fit(s_scores, origin, step);
        var tolerance = Tolerance(origin, step);
        (int First, int Second, double Degrees, double PValue)[] pairs =
        [
            (0, 1, 2.3490753703178850, 0.064247005289456597),
            (0, 2, 2.0347934540365257, 0.081214984040010614),
            (1, 2, 2.2872115246341610, 0.067182887812487971),
        ];
        var all = AgainstMean(fit.Schema);
        foreach (var (first, second, degrees, pValue) in pairs)
        {
            // The size of a row changes nothing.
            var hypothesis = Contrast.Stack(Row(first, 1e-100), Row(second, 1e50)).EqualTo();
            var test = fit.WaldTest(hypothesis);
            Assert.Equal(2, test.NumeratorDegreesOfFreedom);
            Close([10.983391239326865, degrees, pValue], [test.Statistic, test.DenominatorDegreesOfFreedom, test.PValue], tolerance);
            var adjusted = fit.KenwardRoger.WaldTest(hypothesis);
            Close([10.384392559846363, 2.8846047877771041, 0.048085470980879241, 0.98797724291289203],
                [adjusted.Statistic, adjusted.DenominatorDegreesOfFreedom, adjusted.PValue, adjusted.Scaling], tolerance);
        }

        Contrast Row(int arm, double unit) =>
            Contrast.Linear(fit.Schema, Array.ConvertAll(all.RowSpan(arm).ToArray(), weight => weight * unit));
    }

    [Theory]
    [MemberData(nameof(Units))]
    public void EachArmAgainstTheMeanOfAllIsRefused(double origin, double step)
    {
        // The three rows add up to zero. Rounding decides what is left of them, so this uses every rotation of the scores.
        double[] effects = [0, 4, -3, 5, 1, -4];
        List<string> answered = [];
        for (var turn = 0; turn < s_scores.Length; turn++)
        {
            var fit = Fit([.. s_schools.Select((school, i) => effects[school] + s_scores[(i + turn) % s_scores.Length])], origin, step);
            var hypothesis = AgainstMean(fit.Schema).EqualTo();
            Refuse("Satterthwaite", () => fit.WaldTest(hypothesis));
            Refuse("Kenward-Roger", () => fit.KenwardRoger.WaldTest(hypothesis));

            void Refuse(string method, Func<object> test)
            {
                try
                {
                    answered.Add($"rotation {turn}, {method}: {test()}");
                }
                catch (ArgumentException exception) when (exception.Message.Contains("independent contrast rows", StringComparison.Ordinal))
                {
                    Assert.Equal("hypothesis", exception.ParamName);
                }
            }
        }

        Assert.Empty(answered);
    }

    [Theory]
    [InlineData(4e6, 0, 1)]
    [InlineData(4e6, 2021, 1)]
    [InlineData(4, 1.75e9, 1)]
    public void ATrendDoesNotChangeAComparisonOfArms(double trend, double origin, double step)
    {
        // The model has a slope, so it takes up any trend. The terms are at most about 1e13 residual standard deviations.
        var plain = Fit(s_scores, 0, 1);
        var steep = Fit(WithTrend(trend), origin, step);
        var (expected, actual) = (plain.WaldTest(FirstTwo(plain)), steep.WaldTest(FirstTwo(steep)));
        Close([expected.Statistic, expected.DenominatorDegreesOfFreedom], [actual.Statistic, actual.DenominatorDegreesOfFreedom], 0.01);
        var (adjusted, steepAdjusted) = (plain.KenwardRoger.WaldTest(FirstTwo(plain)), steep.KenwardRoger.WaldTest(FirstTwo(steep)));
        Close([adjusted.Statistic, adjusted.DenominatorDegreesOfFreedom], [steepAdjusted.Statistic, steepAdjusted.DenominatorDegreesOfFreedom], 0.01);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASteepTrendFarFromZeroHasNoSmallSampleTests(bool reload)
    {
        // The coefficients of the arms are about 7e15, where neighboring doubles differ by one. That is close to the
        // residual standard deviation, so rounding moves the fitted values by about as much as the errors do. The schools
        // differ by more here, because rounding could otherwise make their variance zero.
        double[] scores = [.. WithTrend(4e6).Select((score, row) => score + (s_schools[row] % 2 == 0 ? -2 : 2))];
        var fit = Fit(scores, 1.75e9, 1);
        Assert.False(fit.IsSingular);
        if (reload)
        {
            using var stream = new MemoryStream();
            fit.Save(stream, includeKenwardRoger: true);
            stream.Position = 0;
            fit = GeneralizedLinearMixedModel.Load(stream);
        }

        Func<object>[] tests =
        [
            () => fit.GetCoefficientTest(0),
            () => fit.TTest(Contrast.Linear(fit.Schema, [1, -1, 0, 0]).EqualTo()),
            () => fit.WaldTest(FirstTwo(fit)),
            () => fit.Estimate(AgainstMean(fit.Schema)),
            () => fit.KenwardRoger,
        ];
        foreach (var test in tests)
        {
            var exception = Assert.Throws<InvalidOperationException>(test);
            Assert.Contains("Subtract an origin", exception.Message, StringComparison.Ordinal);
        }
    }

    private static double[] WithTrend(double trend) => [.. s_scores.Select((score, row) => score + trend * s_times[row])];

    private static LinearHypothesis FirstTwo(MixedModelFit fit)
    {
        var all = AgainstMean(fit.Schema);
        return Contrast.Stack(Contrast.Linear(fit.Schema, all.RowSpan(0)), Contrast.Linear(fit.Schema, all.RowSpan(1))).EqualTo();
    }

    // The search for the variances stops within about 1e-6 of the maximum. The terms of a contrast are larger than its
    // standard error by about the distance of the times from zero, in steps. Each rounds by up to 2^-53 of its size, and this
    // allows for 32 of them.
    private static double Tolerance(double origin, double step) => 1e-6 + Math.ScaleB(origin / step, -48);

    private static void Close(double[] expected, double[] actual, double tolerance)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(1, actual[i] / expected[i], tolerance);
        }
    }

    private static MixedModelFit Fit(double[] scores, double origin, double step)
    {
        var design = new DesignMatrixBuilder().Categorical<int>("arm", [.. s_schools.Select(school => school / 2)], [0, 1, 2], Coding.Indicators())
            .Continuous<double>("time", [.. s_times.Select(time => origin + step * time)]).Build();
        var schools = GroupIndex.Create(Series.Create(s_schools, name: "school"), [0, 1, 2, 3, 4, 5]);
        var spec = new RegressionSpec(design, Response.Gaussian(scores), Link.Identity)
            .WithVarying(schools, new DesignMatrixBuilder(scores.Length).Intercept().Build());
        return GeneralizedLinearMixedModel.Fit(spec, tolerance: 1e-9).GetFitOrThrow();
    }

    private static Contrast AgainstMean(DesignSchema schema) => Contrast.Stack([.. Enumerable.Range(0, 3).Select(row =>
        Contrast.Linear(schema, [.. Enumerable.Range(0, 3).Select(arm => (arm == row ? 1 : 0) - 1.0 / 3), 0]))]);
}
