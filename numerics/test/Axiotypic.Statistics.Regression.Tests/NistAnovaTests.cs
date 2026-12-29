// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed class NistAnovaTests
{
    private static readonly JsonElement s_cases = ReferenceFile.Load("nist_anova.json").GetProperty("cases");

    public static TheoryData<string> Datasets => ReferenceFile.Names(s_cases);

    [Fact]
    public void ReferenceCollectionContainsAllAnalysisOfVarianceDatasets()
    {
        Assert.Equal(11, Datasets.Count);
        Assert.Equal(60_094, Datasets.Sum(row => Observations(row.Data).Response.Length));
    }

    [Theory]
    [InlineData("SmLs01", 1.4)]
    [InlineData("SmLs02", 1.4)]
    [InlineData("SmLs03", 1.4)]
    [InlineData("SmLs04", 1_000_000.4)]
    [InlineData("SmLs05", 1_000_000.4)]
    [InlineData("SmLs06", 1_000_000.4)]
    [InlineData("SmLs07", 1_000_000_000_000.4)]
    [InlineData("SmLs08", 1_000_000_000_000.4)]
    [InlineData("SmLs09", 1_000_000_000_000.4)]
    public void GeneratedDatasetsKeepTheirOffset(string name, double first)
    {
        // The certified values are the same for each offset, so no other test here would notice a lost one.
        Assert.Equal(first, Observations(name).Response[0]);
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void VariationWithinTreatmentsMatchesCertifiedValues(string name)
    {
        var fit = Fit(name);

        Check(name, "withinSS", fit.ResidualSumOfSquares);
        Check(name, "withinMS", fit.ResidualVariance);
        Check(name, "sigma", fit.ResidualStandardDeviation);
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void VariationBetweenTreatmentsMatchesCertifiedValues(string name)
    {
        // A Gaussian fit solves this regression, but does not report the sum of squares that the treatments explain.
        var spec = Specification(name);
        var solution = MultipleLinearRegression.Fit(
            spec.Design.AsTensorSpan().Slice([0.., 1..]), Observations(name).Response);

        Check(name, "betweenSS", solution.RegressionSumOfSquares);
        Check(name, "betweenMS", solution.RegressionSumOfSquares / solution.ModelDegreesOfFreedom);
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void OverallTestMatchesCertifiedValues(string name)
    {
        var (treatments, response) = Observations(name);
        var groups = treatments[^1];

        var fit = Fit(name);
        var test = fit.OverallTest!.Value;

        Assert.Equal((groups - 1, response.Length - groups), (test.NumeratorDegreesOfFreedom, test.DenominatorDegreesOfFreedom));
        Check(name, "f", test.Statistic);
        Check(name, "r2", fit.RSquared);
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void AnInterceptAndEveryTreatmentGiveTheCertifiedTest(string name)
    {
        // The certified test says that all treatments have the same mean. No single coefficient of this design can be
        // estimated, but the differences between neighboring treatments can.
        var (treatments, response) = Observations(name);
        var groups = treatments[^1];
        var builder = new DesignMatrixBuilder().Intercept();
        for (var group = 1; group <= groups; group++)
        {
            builder.Continuous($"treatment {group}", Array.ConvertAll(treatments, treatment => treatment == group ? 1.0 : 0));
        }

        var design = builder.Build();
        var fit = GeneralizedLinearModel.FitEstimable(new RegressionSpec(design, Response.Gaussian(response), Link.Identity)).GetFitOrThrow();
        Contrast[] differences = [.. Enumerable.Range(1, groups - 1).Select(group =>
        {
            var weights = new double[groups + 1];
            (weights[group], weights[group + 1]) = (1, -1);
            return Contrast.Linear(design.Schema, weights);
        })];
        var test = fit.WaldTest(Contrast.Stack(differences).EqualTo());

        Assert.Equal((groups - 1, response.Length - groups), (test.NumeratorDegreesOfFreedom, test.DenominatorDegreesOfFreedom!.Value));

        // The file allows for one sum over the rows, whose errors partly cancel. This statistic depends on two such
        // sums, the squared lengths of the effects and of the residuals. The data repeat a few values, so the errors
        // can also add up. Allow n half units for each, about the most that adding n squares can change their sum
        // (https://doi.org/10.1137/1.9780898718027, chapter 4). The size of the values does not matter, because the
        // solver first subtracts an origin from them.
        var rounding = response.Length * (Math.BitIncrement(1.0) - 1);
        Check(name, "f", test.Statistic, mostDigits: (int)-Math.Log10(rounding));
    }

    private static GaussianFit Fit(string name)
    {
        return GeneralizedLinearModel.FitGaussian(Specification(name)).GetFitOrThrow();
    }

    private static RegressionSpec Specification(string name)
    {
        var (treatments, response) = Observations(name);
        int[] levels = [.. Enumerable.Range(1, treatments[^1])];
        var design = new DesignMatrixBuilder().Intercept().Categorical<int>("treatment", treatments, levels).Build();
        return new RegressionSpec(design, Response.Gaussian(response), Link.Identity);
    }

    private static (int[] Treatments, double[] Response) Observations(string name)
    {
        var entry = ReferenceFile.Find(s_cases, name);
        var replicates = entry.GetProperty("replicates").GetInt32();
        List<int> treatments = [];
        List<double> response = [];
        foreach (var treatment in entry.GetProperty("treatments").EnumerateArray())
        {
            // The generated treatments repeat their second and third values, so the file leaves out the rest.
            var values = ReferenceFile.Doubles(treatment);
            var number = treatments.LastOrDefault() + 1;
            for (var i = 0; i < replicates; i++)
            {
                treatments.Add(number);
                response.Add(i < values.Length ? values[i] : values[1 + ((i - 1) % 2)]);
            }
        }

        return ([.. treatments], [.. response]);
    }

    private static void Check(string name, string statistic, double actual, int mostDigits = int.MaxValue)
    {
        var entry = ReferenceFile.Find(s_cases, name).GetProperty(statistic);
        var certified = entry.GetProperty("certified").GetDouble();

        // nist_anova.py sets the required digits from the data, not from our results. A test can only ask for fewer.
        var required = Math.Min(mostDigits, entry.GetProperty("digits").GetInt32());

        // The log relative error counts the correct digits. An exact match gives infinity.
        var digits = -Math.Log10(Math.Abs((actual - certified) / certified));
        Assert.True(digits >= required,
            $"{name} {statistic}: {digits:F2} correct digits, {required} required. "
            + $"NIST certifies {certified:R}, got {actual:R}.");
    }
}
