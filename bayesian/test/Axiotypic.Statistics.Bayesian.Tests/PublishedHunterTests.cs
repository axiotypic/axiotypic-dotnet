// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Statistics.Bayesian.Samples;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

// Christensen, Log-Linear Models and Logistic Regression, third edition, section 13.5.
public sealed class PublishedHunterTests
{
    private static readonly string s_path = Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "hunters.csv");

    [Fact]
    public void C45KeepsEveryHunterIncludingThoseWithNoKills()
    {
        var hunters = ReadHunters();
        Assert.Equal(38, hunters.Length);
        Assert.Equal(1302, hunters.Sum(h => h.Trips));
        Assert.Equal(459, hunters.Sum(h => h.Fish));
        Assert.Equal(["19", "28", "32", "33", "34", "36"], hunters.Where(h => h.Fish == 0).Select(h => h.Name));
    }

    [Fact]
    public void C45TheDesignCentersAgeOncePerPersonBeforeSquaring()
    {
        var hunters = ReadHunters();
        const double mean = 1408.3 / 38;
        Assert.Equal(mean, CatchModel.MeanAge(hunters), 1e-12);
        var design = CatchModel.Rates(hunters).Design;
        Assert.Equal(hunters.Length, design.RowCount);
        for (var i = 0; i < hunters.Length; i++)
        {
            var decades = (hunters[i].Age - mean) / 10;
            Assert.Equal(decades, design[i, 1], 1e-12);
            Assert.Equal(decades * decades, design[i, 2], 1e-12);
        }
    }

    [Fact]
    public void C45RejectsAChangedReadingEvenWhenTheTotalsAgree()
    {
        var csv = File.ReadAllText(s_path);
        var changed = csv.Replace("1,65.8,", "1,62.5,", StringComparison.Ordinal)
            .Replace("2,62.5,", "2,65.8,", StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => HunterData.Verify(changed));
    }

    [Fact]
    public void C45BothFormsGiveTheSameDensityAfterRescalingTheEffects()
    {
        var spec = CatchModel.Rates(ReadHunters());
        const double sd = 0.5;
        double[] z = [.. Enumerable.Range(0, spec.Design.RowCount).Select(i => 0.05 * (i - 19))];
        var centered = LogDensity(CenteredRates(spec), [.. z.Select(value => sd * value)]);
        var noncentered = LogDensity(CatchModel.LogNormalRates(spec), z);

        // Changing from effect to z multiplies the density by sd for each hunter.
        Assert.Equal(z.Length * Math.Log(sd), noncentered - centered, 1e-10);

        static double LogDensity(Model model, double[] effects)
        {
            // Both forms use the same coefficients in decades and the same log precision.
            double[] position = [-1, 0.6, -0.3, Math.Log(1 / (sd * sd)), .. effects];
            return model.Compile().Evaluate(position, new double[position.Length]);
        }
    }

    [Theory]
    [InlineData(true, 4501)]
    [InlineData(false, 4502)]
    [Trait("Tier", "Slow")]
    public void C45BothFormsMatchThePublishedMeans(bool centered, int seed)
    {
        var token = TestContext.Current.CancellationToken;
        var spec = CatchModel.Rates(ReadHunters());
        var options = new NutsOptions((ulong)seed) { Chains = 4, Warmup = 1000, Draws = 10_000, TargetAcceptance = 0.95 };
        var model = centered ? CenteredRates(spec) : CatchModel.LogNormalRates(spec);
        var fit = model.Sample(options, cancellationToken: token);
        var checks = fit.CheckSampling(null, TestContext.Current.CancellationToken);
        Assert.True(checks.Passed, $"Seed {seed}. {checks}");

        Check(fit["betaInYears"].Summary(2, 0.95, token), -0.002747, 0.000676);
        Check(fit["sd"].Summary(0, 0.95, token), 0.437528, 0.098589);

        void Check(ElementSummary summary, double publishedMean, double publishedSd)
        {
            // Table 13.6 gives posterior SDs. Allow for 1,000 effective draws there and require 4,000 here.
            var limit = 0.0000005 + (4 * publishedSd * Math.Sqrt((1.0 / 1000) + (1.0 / 4000)));
            var report = string.Create(CultureInfo.InvariantCulture,
                $"Seed {seed}. Published mean {publishedMean}, limit {limit}. {summary}");
            TestContext.Current.TestOutputHelper?.WriteLine(report);
            Assert.True(summary.EffectiveSampleSize >= 4000, report);
            Assert.True(summary.MeetsMeanTolerance(publishedSd / Math.Sqrt(4000)), report);
            Assert.True(Math.Abs(summary.Mean - publishedMean) <= limit, report);
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void C45TheRateForANewHunterHasTheLogNormalMeanAtFixedParameters()
    {
        const double years = 7.5;
        const double sd = 0.5;
        const int draws = 100_000;
        const ulong seed = 4503;

        // Use the sample's prediction in decades. Only the new hunter's effect varies.
        var model = new Model();
        var effect = model.Parameter("newEffect", new Normal(0, sd));
        var typical = Functions.Sum(CatchModel.Columns(years) * Expr.Constant([-1, 0.6, -0.3]));
        model.Deterministic("rate", Functions.Exp(typical + effect));
        var actual = model.SamplePrior(draws, seed, TestContext.Current.CancellationToken)["rate"].Draws().Average();

        // Compute the log-normal mean and its sampling error with age in years.
        var expected = Math.Exp(-1 + (0.06 * years) - (0.003 * years * years) + (sd * sd / 2));
        var error = expected * Math.Sqrt((Math.Exp(sd * sd) - 1) / draws);
        var report = $"Seed {seed}. Expected {expected} ± {5 * error}, got {actual}.";
        TestContext.Current.TestOutputHelper?.WriteLine(report);
        Assert.True(Math.Abs(actual - expected) <= 5 * error, report);
    }

    // CatchRates multiplies a standard normal by the fitted standard deviation. Draw the effect directly here.
    private static Model CenteredRates(RegressionSpec spec)
    {
        var model = new Model();
        var columns = spec.Design.Schema.Columns;
        var scale = Math.Sqrt(1000);
        var beta = model.CoefficientsByColumn("beta", spec.Design.Schema, [
            (columns[0], new Normal(0, scale)), (columns[1], new Normal(0, 10 * scale)), (columns[2], new Normal(0, 100 * scale))]);
        double[] perYear = [1, 0.1, 0.01];
        model.Deterministic("betaInYears", beta.Values * perYear);
        var precision = model.Parameter("precision", new Gamma(0.001, 0.001));
        var sd = model.Deterministic("sd", Functions.Exp(-0.5 * Functions.Log(precision)));
        var effect = model.Parameter("effect", new Normal(0, sd), new Dimension("hunter", spec.Design.RowCount));
        model.Observe("kills", spec, beta, additionalPredictor: effect);
        return model;
    }

    private static Angler[] ReadHunters()
    {
        var checksum = HunterData.Verify(File.ReadAllText(s_path));
        Assert.Equal("57BEBE9BD105FC8BD09AE1DF8988BE8730B47727ACB79E8E5881DE4487912561", checksum);
        return CatchModel.Read(s_path);
    }
}
