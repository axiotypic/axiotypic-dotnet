// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.SavedPosteriorFiles;
using static Axiotypic.Statistics.Bayesian.ZeroSumEffectsTests;

namespace Axiotypic.Statistics.Bayesian;

public sealed class ZeroSumCoordinatesTests
{
    private static readonly ZeroSumCoordinates[] s_forms = [ZeroSumCoordinates.StandardNormal, ZeroSumCoordinates.Scaled];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // One row of the table gives one set of groups instead. The first group or cell has one count, the second two, the third
    // three, the fourth one and so on.
    private static Model Declare(int rows, int columns, ZeroSumCoordinates? coordinates)
    {
        var model = new Model();
        var average = model.Parameter("average", new Normal(0, 2));
        var scale = model.Parameter("scale", new HalfNormal(1));
        var effect = Effects(model, scale, rows, columns, coordinates);
        int[] cells = [.. Enumerable.Range(0, rows * columns).SelectMany(i => Enumerable.Repeat(i, 1 + (i % 3)))];
        model.Observe("y", new Poisson(Functions.Exp(average + Functions.Gather(effect, cells))),
            Response.Poisson([.. cells.Select((_, i) => (7 * i) % 11)]));
        return model;
    }

    private static Expr Effects(Model model, DistributionInput scale, int rows, int columns, ZeroSumCoordinates? coordinates)
    {
        var (row, column) = (new Dimension("row", rows), new Dimension("column", columns));
        return (rows, coordinates) switch
        {
            (1, { } form) => model.ZeroSumEffects("effect", scale, column, form),
            (1, null) => model.ZeroSumEffects("effect", scale, column),
            (_, { } form) => model.ZeroSumTable("effect", scale, row, column, form).Values,
            _ => model.ZeroSumTable("effect", scale, row, column).Values,
        };
    }

    private static int Sampled(int rows, int columns) => Math.Max(rows - 1, 1) * (columns - 1);

    // The scaled values are the standard normal ones times the scale, so their density is lower by the logarithm of the scale
    // for each value.
    [Theory]
    [InlineData(1, 2)]
    [InlineData(1, 5)]
    [InlineData(1, 30)]
    [InlineData(2, 2)]
    [InlineData(4, 6)]
    public void BothFormsHaveTheSameDensityAfterTheChangeOfVariables(int rows, int columns)
    {
        var standard = Declare(rows, columns, ZeroSumCoordinates.StandardNormal).Compile();
        var scaled = Declare(rows, columns, ZeroSumCoordinates.Scaled).Compile();
        double[] z = [.. Enumerable.Range(0, Sampled(rows, columns)).Select(j => Math.Sin(1 + (2.0 * j)))];
        foreach (var scale in new[] { 0.05, 0.7, 3 })
        {
            double[] left = [0.4, Math.Log(scale), .. z];
            double[] right = [0.4, Math.Log(scale), .. z.Select(value => scale * value)];
            Assert.All(EffectsAt(standard, left), (effect, i) => Assert.Equal(effect, EffectsAt(scaled, right)[i], 1e-12));
            var gradient = new double[left.Length];
            Assert.Equal(standard.Evaluate(left, gradient), scaled.Evaluate(right, gradient) + (z.Length * Math.Log(scale)), 1e-10);
            GraphTests.CheckGradient(scaled, right, 1e-6);
        }
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(3, 4)]
    public void TheDefaultFormIsTheStandardNormalForm(int rows, int columns)
    {
        var options = new NutsOptions(5) { Chains = 2, Warmup = 50, Draws = 50 };
        var expected = Declare(rows, columns, null).Sample(options, cancellationToken: Token);
        var actual = Declare(rows, columns, ZeroSumCoordinates.StandardNormal).Sample(options, cancellationToken: Token);
        Assert.Equal(["average", "scale", "effect.z", "effect"], expected.Variables.Select(v => v.Name));
        Assert.All(expected.Variables, variable => Assert.Equal(variable.Draws(), actual[variable.Name].Draws()));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(1, 30)]
    [InlineData(4, 6)]
    public void EveryDrawOfTheScaledFormAddsUpToZero(int rows, int columns)
    {
        var model = Declare(rows, columns, ZeroSumCoordinates.Scaled);
        ParameterDraws[] sources =
        [
            model.SamplePrior(1000, 3, Token),
            model.Sample(new NutsOptions(4) { Chains = 2, Warmup = 200, Draws = 250 }, cancellationToken: Token),
        ];
        foreach (var source in sources)
        {
            Assert.Equal(["average", "scale", "effect.scaled", "effect"], source.Variables.Select(v => v.Name));
            Assert.Equal(Sampled(rows, columns), source["effect.scaled"].Length);
            for (var draw = 0; draw < source.Chains * source.Draws; draw++)
            {
                double[] effects = [.. Enumerable.Range(0, rows * columns).Select(i => source["effect"].Draws(i)[draw])];
                var limit = 1e-12 * effects.Max(Math.Abs);
                Assert.True(limit > 0);
                Assert.All(effects.Chunk(columns), row => Assert.InRange(row.Sum(), -limit, limit));
                if (rows > 1)
                {
                    Assert.All(Enumerable.Range(0, columns),
                        j => Assert.InRange(effects.Where((_, i) => i % columns == j).Sum(), -limit, limit));
                }
            }
        }
    }

    // The default form has its own tests of the whole covariance. Here one variance and one covariance show the scale.
    [Theory]
    [InlineData(1, 5)]
    [InlineData(4, 6)]
    public void PriorDrawsOfTheScaledFormHaveTheDocumentedCovariance(int rows, int columns)
    {
        const int Draws = 40_000;
        const double Scale = 2;
        var model = new Model();
        Effects(model, Scale, rows, columns, ZeroSumCoordinates.Scaled);
        var values = model.SamplePrior(Draws, 1728, Token)["effect"];
        var share = rows == 1 ? 1 : 1 - (1.0 / rows);
        var variance = Scale * Scale * share * (1 - (1.0 / columns));
        Check(0, 0, variance);
        Check(0, 1, -Scale * Scale * share / columns);
        Check(columns - 1, columns - 1, variance);

        // For normal values with mean zero and covariance C, a product has variance C[i, i] C[j, j] + C[i, j]².
        void Check(int i, int j, double expected)
        {
            var error = Math.Sqrt(((variance * variance) + (expected * expected)) / Draws);
            Assert.InRange(values.Draws(i).Zip(values.Draws(j), (x, y) => x * y).Average(), expected - (5 * error), expected + (5 * error));
        }
    }

    [Theory]
    [InlineData(1, ZeroSumCoordinates.StandardNormal, ZeroSumCoordinates.Scaled, "'effect.scaled' where the file has 'effect.z'")]
    [InlineData(1, ZeroSumCoordinates.Scaled, ZeroSumCoordinates.StandardNormal, "'effect.z' where the file has 'effect.scaled'")]
    [InlineData(3, ZeroSumCoordinates.StandardNormal, ZeroSumCoordinates.Scaled, "'effect.scaled' where the file has 'effect.z'")]
    [InlineData(3, ZeroSumCoordinates.Scaled, ZeroSumCoordinates.StandardNormal, "'effect.z' where the file has 'effect.scaled'")]
    public void ASavedPosteriorNeedsTheFormOfItsFit(int rows, ZeroSumCoordinates saved, ZeroSumCoordinates declared, string part)
    {
        var loaded = Reload(Fit(Declare(rows, 3, saved)));
        Declare(rows, 3, saved).PredictExpectedResponse(loaded, Token);
        var error = Assert.Throws<ArgumentException>(() => Declare(rows, 3, declared).PredictExpectedResponse(loaded, Token));
        Assert.Contains(part, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AReloadedPosteriorOfTheScaledFormPredictsAtTheFittedGroups()
    {
        var loaded = Reload(Fit(Declare("North", "South", "East")));
        var means = Declare("North", "South", "East").PredictExpectedResponse(loaded, Token)["next"];
        for (var chain = 0; chain < loaded.Chains; chain++)
        {
            for (var draw = 0; draw < loaded.Draws; draw++)
            {
                var values = loaded.GetDraw(chain, draw);
                Assert.Equal(values["average"] + values["region", 2], means.Draws(0)[(chain * loaded.Draws) + draw], 12);
                Assert.Equal(values["average"] + values["region", 0], means.Draws(1)[(chain * loaded.Draws) + draw], 12);
            }
        }

        var error = Assert.Throws<ArgumentException>(() => Declare("South", "North", "East").PredictExpectedResponse(loaded, Token));
        Assert.Contains("'region' have other", error.Message, StringComparison.Ordinal);

        // The example in the guide, with the levels in any order.
        static Model Declare(params string[] levels)
        {
            string[] region = ["North", "South", "East", "North", "South", "East"];
            var regions = GroupIndex.Create(Series.Create(region, name: "region"), levels);
            var model = new Model();
            var average = model.Parameter("average", new Normal(0, 5));
            var scale = model.Parameter("scale", new HalfNormal(1));
            var effect = model.ZeroSumEffects("region", scale, Dimension.ForGroups(regions), ZeroSumCoordinates.Scaled);
            model.Observe("y", new Normal(average + effect[regions], 0.5), [2.1, 3.4, 2.9, 1.8, 3.9, 3.2]);
            model.Outcome("next", new Normal(average + effect[regions.Map([levels[2], levels[0]])], 0.5), 2);
            return model;
        }
    }

    // The density checks the scale even if only predictions use the effects, or nothing does.
    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 3)]
    public void ACalculatedScaleMustBePositive(int rows, int columns)
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var effects = Effects(model, x + 1, rows, columns, ZeroSumCoordinates.Scaled);
        CheckRejection();
        model.Outcome("next", new Normal(effects, 1), effects.Length);
        CheckRejection();
        model.Observe("y", new Normal(effects, 1), [.. Enumerable.Range(1, effects.Length).Select(i => (double)i)]);
        CheckRejection();
        Assert.Throws<ArithmeticException>(() => model.SamplePrior(200, 1, Token));

        void CheckRejection()
        {
            var compiled = model.Compile();
            GraphTests.CheckGradient(compiled, [0.25, 0.5, -1]);
            Assert.Equal(double.NegativeInfinity, compiled.Evaluate([-1, 0.5, -1], new double[3]));
            Assert.Equal(double.NegativeInfinity, compiled.Evaluate([-1.5, 0.5, -1], new double[3]));
        }
    }

    // Functions.Log finds the logarithm of each of these scales from x, even where the scale itself rounds to zero.
    [Theory]
    [InlineData("exponential", -800)]
    [InlineData("complement", 10)]
    public void AScaleThatRoundsToZeroIsNotPositive(string kind, double zero)
    {
        // Sampled values of zero would otherwise hide a scale of zero.
        foreach (var values in new[] { 0.0, 0.5 })
        {
            var target = Declare(0).Compile();
            var gradient = new double[3];
            Assert.True(double.IsFinite(target.Evaluate([1, values, values], gradient)));
            Assert.Equal(double.NegativeInfinity, target.Evaluate([zero, values, values], gradient));
        }

        Assert.Throws<ArithmeticException>(() => Declare(zero).SamplePrior(5, 1, Token));

        Model Declare(double mean)
        {
            var model = new Model();
            var x = model.Parameter("x", new Normal(mean, 0.01));
            model.ZeroSumEffects("group", kind == "exponential" ? Functions.Exp(x) : 1 - Functions.Phi(x), new Dimension("group", 3),
                ZeroSumCoordinates.Scaled);
            return model;
        }
    }

    // Every effect depends on all the sampled values, so no value can stand for a new group.
    [Theory]
    [InlineData(1, 5, "effect")]
    [InlineData(1, 5, "effect.scaled")]
    [InlineData(3, 4, "effect")]
    [InlineData(3, 4, "effect.scaled")]
    public void AnAverageOverANewGroupIsRefused(int rows, int columns, string name)
    {
        var model = Declare(rows, columns, ZeroSumCoordinates.Scaled);
        var fit = Fit(model);
        Assert.Throws<ArgumentException>("averageOver", () => model.LogLikelihood(fit, "y", name, Token));
    }

    [Fact]
    public void AScopeAddsItsNameToTheScaledValues()
    {
        var model = new Model();
        var scope = model.Scope("survey");
        scope.ZeroSumEffects("wave", 1, new Dimension("wave", 2), ZeroSumCoordinates.Scaled);
        scope.ZeroSumTable("item", 1, new Dimension("item", 2), new Dimension("wave", 2), ZeroSumCoordinates.Scaled);
        Assert.Equal(["survey.wave.scaled", "survey.item.scaled"], model.Compile().Parameters.Select(p => p.Name));
    }

    [Fact]
    public void AnInvalidCallLeavesTheModelUnchanged()
    {
        var model = new Model();
        var dimension = new Dimension("group", 3);
        model.Parameter("taken.scaled", new Normal(0, 1));
        Assert.Throws<ArgumentException>("name", () => model.ZeroSumEffects("taken", 1, dimension, ZeroSumCoordinates.Scaled));
        Assert.Throws<ArgumentException>("name", () => model.ZeroSumTable("taken", 1, dimension, dimension, ZeroSumCoordinates.Scaled));
        Assert.Throws<ArgumentOutOfRangeException>("scale", () => model.ZeroSumEffects("group", 0, dimension, ZeroSumCoordinates.Scaled));
        Assert.Throws<ArgumentOutOfRangeException>("coordinates", () => model.ZeroSumEffects("group", 1, dimension, (ZeroSumCoordinates)2));
        Assert.Throws<ArgumentOutOfRangeException>("coordinates",
            () => model.ZeroSumTable("group", 1, dimension, dimension, (ZeroSumCoordinates)(-1)));
        Assert.Equal(["taken.scaled"], model.Compile().Parameters.Select(p => p.Name));

        // The failed calls leave the name free, and the other form does not use the taken name.
        model.ZeroSumEffects("group", 1, dimension, ZeroSumCoordinates.Scaled);
        model.ZeroSumEffects("taken", 1, dimension);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(1, 8)]
    [InlineData(4, 5)]
    public void BothFormsGiveTheSamePosterior(int rows, int columns)
    {
        var fits = s_forms.Select((form, i) =>
        {
            var fit = Simulate(rows, columns, 8, 1728, form).Sample(
                new NutsOptions((ulong)(67 + i)) { Warmup = 1000, Draws = 4000, TargetAcceptance = 0.95 }, cancellationToken: Token);
            var check = fit.CheckSampling();
            Assert.True(check.Passed, $"{form}. {check}");
            return fit;
        }).ToArray();
        foreach (var name in new[] { "average", "scale", "effect" })
        {
            for (var i = 0; i < fits[0][name].Length; i++)
            {
                var left = fits[0][name].Summary(i, 0.95, Token);
                var right = fits[1][name].Summary(i, 0.95, Token);
                var error = Math.Sqrt(Math.Pow(left.MonteCarloStandardError, 2) + Math.Pow(right.MonteCarloStandardError, 2));
                Assert.True(Math.Abs(left.Mean - right.Mean) <= 5 * error, $"{left} {right}");
            }
        }
    }

    // One dataset can fail on one platform and pass on another, so the limit is for the total.
    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(1, 5)]
    [InlineData(1, 30)]
    [InlineData(4, 6)]
    public void TheScaledFormPassesTheChecksWithManyRowsPerGroup(int rows, int columns)
    {
        const int Datasets = 20;
        var failed = new string?[Datasets];
        Parallel.For(0, Datasets, new ParallelOptions { CancellationToken = Token }, i =>
        {
            var check = Simulate(rows, columns, 64, (ulong)i, ZeroSumCoordinates.Scaled)
                .Sample(new NutsOptions((ulong)i) { MaxDegreeOfParallelism = 1 }, cancellationToken: Token).CheckSampling();
            failed[i] = check.Passed ? null : $"Dataset {i}. {check}";
        });
        Assert.True(failed.Count(f => f is not null) <= 2, string.Join(Environment.NewLine, failed.Where(f => f is not null)));
    }

    // The standard deviation is 1 between the groups and within them. The model of a table has no effects for its rows and
    // columns, so the data have none either.
    private static Model Simulate(int rows, int columns, int repeats, ulong seed, ZeroSumCoordinates coordinates)
    {
        var rng = new Philox((1_728UL << 32) | seed);
        double Draw() => NormalDistribution.Standard.Sample(rng);
        double[] table = [.. Enumerable.Range(0, rows * columns).Select(_ => Draw())];
        if (rows > 1)
        {
            double[] rowMeans = [.. table.Chunk(columns).Select(row => row.Average())];
            double[] columnMeans = [.. Enumerable.Range(0, columns).Select(j => table.Where((_, i) => i % columns == j).Average())];
            table = [.. table.Select((value, i) => value - rowMeans[i / columns] - columnMeans[i % columns])];
        }

        int[] cells = [.. Enumerable.Range(0, table.Length * repeats).Select(i => i % table.Length)];
        double[] y = [.. cells.Select(cell => 2 + table[cell] + Draw())];
        var model = new Model();
        var average = model.Parameter("average", new Normal(0, 5));
        var scale = model.Parameter("scale", new HalfNormal(2));
        var effect = Effects(model, scale, rows, columns, coordinates);
        model.Observe("y", new Normal(average + Functions.Gather(effect, cells), 1), y);
        return model;
    }
}
