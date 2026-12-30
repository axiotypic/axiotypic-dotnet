// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Checks the single nodes for normal log densities against the same formula with a node for each operation.
/// <see cref="DistributionReferenceTests"/> compares them with high-precision values.
/// </summary>
public sealed class NormalDensityKernelsTests
{
    // Values below and above the length where vectors start, and around the chunk of 256 values.
    public static TheoryData<int> Lengths => [1, 2, 15, 16, 17, 255, 256, 257, 700];

    public static TheoryData<int> DataLengths => [16, 17, 255, 256, 257, 700];

    [Theory]
    [MemberData(nameof(Lengths))]
    public void ConstantInputsGiveTheBitsOfTheFormula(int length)
    {
        var random = new Philox(length);
        var weights = Uniform(random, length);
        weights[0] = 0;
        foreach (var (mean, deviation, spread) in new[]
        {
            (0, 1, 4), (0.3, 0.7, 3), (-2e3, 1e-3, 0.1), (0, 1e-300, 1e-299), (0, 1e-308, 1e-308), (1e300, 1e300, 1e300),
            (0, double.MaxValue, double.MaxValue),
        })
        {
            double[] position = [.. Uniform(random, length).Select(u => mean + (u * spread))];
            foreach (var weight in new Expr[] { 1, Expr.Constant(weights) })
            {
                Expr Single(Expr x)
                {
                    var terms = new Normal(mean, deviation).LogTerms(x);
                    Assert.Equal(Operation.NormalPrior, terms.Unnamed.Operation);
                    return terms;
                }

                var (value, gradient) = Evaluate(position, x => Sum(weight * Single(x)));
                var (expected, expectedGradient) = Evaluate(position, x => Sum(weight * Formula(x, mean, deviation)));
                Assert.True(double.IsFinite(expected));
                Assert.Equal(expected, value);
                Assert.Equal(expectedGradient, gradient);
            }
        }
    }

    // The first coordinate is the mean and the second the standard deviation. The rest are one effect for each row.
    [Theory]
    [MemberData(nameof(DataLengths))]
    public void DataWithACommonDeviationMatchTheFormula(int rows)
    {
        var random = new Philox(rows);
        var effects = Uniform(random, rows);
        double[] position = [0.4, 1.7, .. effects];
        var data = Uniform(random, rows);
        var weights = Uniform(random, rows);
        weights[^1] = 0;
        var first = new int[rows];
        foreach (var weight in new Expr[] { 1, Expr.Constant(weights) })
        {
            foreach (var inputs in new Func<Expr, (Expr Mean, Expr Deviation)>[]
            {
                x => (x[0] + Gather(x, [.. Enumerable.Range(2, rows)]), x[1]),
                x => (x[0], x[1]),
                x => (Gather(x, first), 0.6),
                x => (Expr.Constant(effects), x[1]),
                x => (-0.2, x[1]),
                x => (x[0], x[0]),
            })
            {
                Expr Single(Expr x)
                {
                    var (mean, deviation) = inputs(x);
                    var terms = new Normal(mean, deviation).LogDensities(data);
                    Assert.Equal(Operation.NormalData, terms.Unnamed.Operation);
                    return terms;
                }

                Expr Separate(Expr x)
                {
                    var (mean, deviation) = inputs(x);
                    return Formula(Expr.Constant(data), mean, deviation);
                }

                var (value, gradient) = Evaluate(position, x => Sum(weight * Single(x)));
                var (expected, expectedGradient) = Evaluate(position, x => Sum(weight * Separate(x)));
                // Each row adds terms and derivatives with a size of about ten or less.
                var tolerance = 1e-14 * rows;
                Assert.Equal(expected, value, tolerance);
                Assert.All(expectedGradient.Zip(gradient), pair => Assert.Equal(pair.First, pair.Second, tolerance));
                Assert.Contains(expectedGradient, slope => Math.Abs(slope) > 1000 * tolerance);
            }
        }
    }

    // The reciprocal of these deviations overflows or is subnormal, so the kernel has to divide.
    [Theory]
    [InlineData(double.Epsilon, 1)]
    [InlineData(1e-309, 0.75)]
    [InlineData(1e308, 1.7)]
    [InlineData(double.MaxValue, 1)]
    public void ADeviationWithoutANormalReciprocalMatchesTheFormula(double deviation, double distance)
    {
        var data = new double[20];
        Array.Fill(data, distance * deviation);
        double[] position = [0, deviation];
        // The weight keeps the derivatives for the smallest deviations below the largest double.
        const double Weight = 1e-300;
        var (value, gradient) = Evaluate(position, x => Sum(Weight * new Normal(x[0], x[1]).LogDensities(data)));
        var (expected, expectedGradient) = Evaluate(position, x => Sum(Weight * Formula(Expr.Constant(data), x[0], x[1])));
        Assert.True(double.IsFinite(expected) && expected != 0);
        Assert.Equal(1, value / expected, 1e-14);
        for (var i = 0; i < gradient.Length; i++)
        {
            // A distance of one deviation is the maximum, where the slope for the deviation is zero.
            Assert.Equal(expectedGradient[i], gradient[i], 1e-13 * Math.Abs(expectedGradient[0]));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ADeviationThatIsNotPositiveRejectsThePosition(double deviation)
    {
        var model = new Model();
        var x = model.FreeParameter("x", new Dimension("input", 2));
        model.AddLogDensity(Sum(new Normal(x[0], x[1]).LogDensities(new double[20])));
        var gradient = new double[2];
        // The first mean equals the data and the second does not.
        Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([0, deviation], gradient));
        Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([1, deviation], gradient));
        Assert.All(gradient, slope => Assert.True(double.IsNaN(slope)));
    }

    // Far from both means, one component of the mixture gets a weight that rounds to zero.
    [Fact]
    public void AMixtureMatchesTheFormula()
    {
        double[] data = [.. Enumerable.Range(-10, 21).Select(i => 10.0 * i)];
        double[] position = [-3, 0.9, 5, 1.4];
        var (value, gradient) = Evaluate(position, x =>
            Sum(LogAddExp(new Normal(x[0], x[1]).LogDensities(data), new Normal(x[2], x[3]).LogDensities(data))));
        var y = Expr.Constant(data);
        var (expected, expectedGradient) = Evaluate(position,
            x => Sum(LogAddExp(Formula(y, x[0], x[1]), Formula(y, x[2], x[3]))));
        Assert.Equal(1, value / expected, 1e-14);
        Assert.All(expectedGradient.Zip(gradient), pair => Assert.Equal(1, pair.Second / pair.First, 1e-13));
    }

    [Fact]
    public void LogDensitiesKeepTheNamesAndGroupsOfTheMean()
    {
        string[] names = [.. Enumerable.Range(0, 20).Select(i => $"site {i}")];
        string[] reversed = [.. names.Reverse()];
        var data = new double[20];
        var model = new Model();
        var named = model.Parameter("named", new Normal(0, 1), new Dimension("site", names));
        var terms = new Normal(named, 2).LogDensities(data);
        Assert.Equal(Operation.NormalData, terms.Unnamed.Operation);
        Assert.Throws<ArgumentException>("dimension", () => model.Deterministic("wrong", terms, new Dimension("site", reversed)));
        model.Deterministic("right", terms, new Dimension("site", names));

        var groups = GroupIndex.Create(Series.Create(names, name: "site"), names);
        var grouped = model.ParameterBy("grouped", new Normal(0, 1), groups);
        Assert.Equal(20, new Normal(grouped, 2).LogDensities(data)[groups].Length);
    }

    private static Expr Formula(Expr y, Expr mean, Expr deviation)
    {
        var z = (y - mean) / deviation;
        return ((-0.5 * z) * z) - Log(deviation) - (0.5 * Math.Log(2 * Math.PI));
    }

    private static (double Value, double[] Gradient) Evaluate(double[] position, Func<Expr, Expr> density)
    {
        var model = new Model();
        var x = model.FreeParameter("x", new Dimension("coordinate", position.Length));
        // The first term uses every coordinate, because a density can leave some of them out.
        model.AddLogDensity(0 * Sum(0 * x));
        model.AddLogDensity(density(x));
        var gradient = new double[position.Length];
        return (model.Compile().Evaluate(position, gradient), gradient);
    }

    private static double[] Uniform(Philox random, int length) =>
        [.. Enumerable.Range(0, length).Select(_ => (2 * random.NextDouble()) - 1)];
}
