// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Checks the likelihood of a whole group, averaged over the effect that a new group could have. The expected values are
/// closed forms, sums on a fixed grid, and integrals from two other programs. ReferenceValues/README.md describes those.
/// </summary>
public sealed class GroupAverageTests
{
    private static readonly JsonElement s_data = ReferenceFile.Load("group_average.json");
    private static readonly double s_logRootTwoPi = 0.5 * Math.Log(2 * Math.PI);

    // Three measurements of group 2, two of group 0 and one of group 1. Group 3 has none.
    private static readonly int[] s_codes = [2, 0, 2, 1, 0, 2];
    private static readonly double[] s_y = [1.4, -0.3, 2.1, 0.2, -1.1, 0.9];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GroupIndex<int> People(int[] codes, int count) =>
        GroupIndex.Create(Series.Create(codes, name: "person"), [.. Enumerable.Range(0, count)]);

    [Theory]
    [InlineData("yesNo")]
    [InlineData("counts")]
    [InlineData("studentT")]
    public void EachDrawMatchesTwoOtherPrograms(string response)
    {
        var groups = s_data.GetProperty(response).EnumerateArray().ToArray();
        double[][] rows = [.. groups.Select(group => ReferenceFile.Doubles(group.GetProperty("rows")))];
        int[] codes = [.. rows.SelectMany((row, g) => row.Select(_ => g))];
        double[] y = [.. rows.SelectMany(row => row)];
        int[] item = [.. rows.SelectMany(row => Enumerable.Range(0, row.Length))];
        var people = People(codes, rows.Length);
        var model = new Model();
        var ability = model.ParameterBy("ability",
            new Normal(s_data.GetProperty("mean").GetDouble(), s_data.GetProperty("standardDeviation").GetDouble()), people)[people];
        switch (response)
        {
            case "yesNo":
                var slopes = ReferenceFile.Doubles(s_data.GetProperty("slopes"));
                var difficulties = ReferenceFile.Doubles(s_data.GetProperty("difficulties"));
                double[] slope = [.. item.Select(j => slopes[j])];
                double[] difficulty = [.. item.Select(j => difficulties[j])];
                model.Observe("y", new Binomial(Functions.Logistic(slope * (ability - difficulty))),
                    Response.Bernoulli([.. y.Select(value => (int)value)]));
                break;
            case "counts":
                model.Observe("y", new Poisson(Functions.Exp(ability)), Response.Poisson([.. y.Select(value => (int)value)]));
                break;
            default:
                model.Observe("y", new StudentT(s_data.GetProperty("degreesOfFreedom").GetDouble(), ability,
                    s_data.GetProperty("scale").GetDouble()), y);
                break;
        }

        // Nothing else is unknown, so the average must be the same at each draw, although the effects differ.
        var fit = model.Sample(new NutsOptions(1447) { Chains = 2, Warmup = 200, Draws = 100 }, cancellationToken: Token);
        var terms = model.LogLikelihood(fit, "y", averageOver: "ability", Token);
        Assert.Equal(response == "studentT" ? LikelihoodKind.Density : LikelihoodKind.Probability, terms.Kind);
        Assert.Equal(Enumerable.Range(0, rows.Length), terms.Units);
        var values = Values(terms);
        for (var i = 0; i < values.Length; i++)
        {
            Assert.Equal(groups[i % rows.Length].GetProperty("average").GetDouble(), values[i], 1e-6);
        }
    }

    [Theory]
    [InlineData("effect")]
    [InlineData("standard")]
    [InlineData("scaled")]
    [InlineData("matrix")]
    [InlineData("groupEffects")]
    [InlineData("groupMeans")]
    public void ANormalModelMatchesItsClosedForm(string form)
    {
        var people = People(s_codes, 4);
        var model = new Model();
        var design = new DesignMatrixBuilder(s_y.Length).Intercept().Build();
        var beta = model.Coefficients("mean", design.Schema, new Normal(0, 1));
        var mean = beta.Values[0];
        var sigma = model.Parameter("sigma", new HalfNormal(1));
        var name = form;
        var scaleName = "tau";
        if (form is "groupEffects" or "groupMeans")
        {
            var spec = new RegressionSpec(design, Response.Gaussian(s_y), Link.Identity).WithVarying(people, design);
            var effects = model.GroupEffects("person", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)), beta,
                form == "groupMeans" ? GroupCoordinates.GroupMeans : GroupCoordinates.StandardNormal);
            model.Observe("y", new Normal(mean + effects.Contribution, sigma), s_y);
            (name, scaleName) = ("person.intercept.effect", "person.intercept.scale");
        }
        else
        {
            var tau = model.Parameter("tau", new HalfNormal(1));
            Expr effect;
            if (form is "standard" or "scaled")
            {
                effect = model.Deterministic("scaled", tau * model.ParameterBy("standard", new Normal(0, 1), people));
            }
            else
            {
                effect = model.ParameterBy(form, new Normal(0, tau), people);
            }

            var rows = form == "matrix" ? Functions.Dot(OneColumnPerPerson(), effect) : effect[people];
            model.Observe("y", new Normal(mean + rows, sigma), s_y);
        }

        var fit = model.Sample(new NutsOptions(311) { Chains = 2, Warmup = 300, Draws = 200, TargetAcceptance = 0.95 },
            cancellationToken: Token);
        var terms = model.LogLikelihood(fit, "y", name, Token);
        Assert.Equal([2, 0, 1], terms.Units);
        var (means, taus, sigmas) = (fit["mean"].Draws(), fit[scaleName].Draws(), fit["sigma"].Draws());
        var values = Values(terms);
        for (var draw = 0; draw < means.Length; draw++)
        {
            for (var g = 0; g < 3; g++)
            {
                double[] residuals = [.. s_y.Where((_, row) => s_codes[row] == terms.Units[g]).Select(y => y - means[draw])];
                Assert.Equal(ClosedForm(residuals, taus[draw], sigmas[draw]), values[(draw * 3) + g], 1e-8);
            }
        }
    }

    // With this many rows, the density of the data is a single node of the graph instead of one node per operation.
    [Fact]
    public void ANormalModelWithManyRowsMatchesItsClosedForm()
    {
        int[] codes = [.. Enumerable.Range(0, 24).Select(row => row * row % 5)];
        double[] y = [.. codes.Select((code, row) => (0.5 * code) + Math.Sin(row))];
        var people = People(codes, 5);
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var tau = model.Parameter("tau", new HalfNormal(1));
        var sigma = model.Parameter("sigma", new HalfNormal(1));
        var effect = model.ParameterBy("effect", new Normal(0, tau), people);
        var likelihood = new Normal(mean + effect[people], sigma);
        Assert.Equal(Operation.NormalData, likelihood.LogDensities(y).Unnamed.Operation);
        model.Observe("y", likelihood, y);
        var fit = model.Sample(new NutsOptions(312) { Chains = 2, Warmup = 300, Draws = 100, TargetAcceptance = 0.95 },
            cancellationToken: Token);
        var terms = model.LogLikelihood(fit, "y", "effect", Token);
        Assert.Equal(codes.Distinct(), terms.Units);
        var (means, taus, sigmas) = (fit["mean"].Draws(), fit["tau"].Draws(), fit["sigma"].Draws());
        var values = Values(terms);
        for (var draw = 0; draw < means.Length; draw++)
        {
            for (var g = 0; g < terms.Units.Count; g++)
            {
                double[] residuals = [.. y.Where((_, row) => codes[row] == terms.Units[g]).Select(value => value - means[draw])];
                Assert.Equal(ClosedForm(residuals, taus[draw], sigmas[draw]), values[(draw * terms.Units.Count) + g], 1e-8);
            }
        }
    }

    private static ReadOnlyTensorSpan<double> OneColumnPerPerson()
    {
        var matrix = new double[s_codes.Length * 4];
        for (var row = 0; row < s_codes.Length; row++)
        {
            matrix[(row * 4) + s_codes[row]] = 1;
        }

        return new(matrix, [s_codes.Length, 4]);
    }

    // The rows of a group are normal with variance sigma² + tau² and covariance tau².
    private static double ClosedForm(double[] residuals, double tau, double sigma)
    {
        var n = residuals.Length;
        var mean = residuals.Average();
        var within = residuals.Sum(x => (x - mean) * (x - mean));
        var total = (sigma * sigma) + (n * tau * tau);
        return (-n * s_logRootTwoPi) - ((n - 1) * Math.Log(sigma)) - (0.5 * Math.Log(total)) - (within / (2 * sigma * sigma))
            - (n * mean * mean / (2 * total));
    }

    // A person answers yes where a normal value with standard deviation 1 falls below the row's input. Person 0 has one
    // row. The two rows of person 1 have input 0 plus the effect, so their normal values have correlation tau² / (1 + tau²).
    [Fact]
    public void ANormalProbabilityMatchesTheClosedForm()
    {
        var people = People([0, 1, 1], 2);
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var tau = model.Parameter("tau", new HalfNormal(1));
        var effect = model.ParameterBy("effect", new Normal(0, tau), people);
        double[] x = [1, 0, 0];
        model.Observe("y", new Binomial(Functions.Phi((x * mean) + effect[people])), Response.Bernoulli([1, 1, 0]));
        var fit = model.Sample(new NutsOptions(1524) { Chains = 2, Warmup = 300, Draws = 200, TargetAcceptance = 0.95 },
            cancellationToken: Token);
        var values = Values(model.LogLikelihood(fit, "y", averageOver: "effect", Token));
        var (means, taus) = (fit["mean"].Draws(), fit["tau"].Draws());
        for (var draw = 0; draw < means.Length; draw++)
        {
            var variance = taus[draw] * taus[draw];
            var one = NormalDistribution.Standard.CumulativeProbability(means[draw] / Math.Sqrt(1 + variance));
            var yesThenNo = 0.25 - (Math.Asin(variance / (1 + variance)) / (2 * Math.PI));
            Assert.Equal(Math.Log(one), values[draw * 2], 1e-6);
            Assert.Equal(Math.Log(yesThenNo), values[(draw * 2) + 1], 1e-6);
        }
    }

    [Fact]
    public void TheScoreHasTheSameGroupsAsByGroup()
    {
        var people = People(s_codes, 4);
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var effect = model.ParameterBy("effect", new Normal(0, 0.8), people);
        model.Observe("y", new Normal(mean + effect[people], 1), s_y);
        // This factor does not depend on the effect, so it changes nothing here.
        model.AddLogDensity(-0.1 * mean * mean);
        var fit = model.Sample(new NutsOptions(77), cancellationToken: Token);
        var fitted = model.LogLikelihood(fit, "y", Token).ByGroup(s_codes);
        var average = model.LogLikelihood(fit, "y", averageOver: "effect", Token);
        Assert.Equal(fitted.Units, average.Units);
        Assert.Equal(fitted.Distribution, average.Distribution);
        Assert.Null(Record.Exception(() => ModelComparison.Compare(fitted.Loo(Token), average.Loo(Token))));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ALargeTestHasNoWarningsAndMatchesAGrid()
    {
        const int People = 500;
        const int Items = 20;
        var random = new Philox(1447);
        double[] trueDifficulty = [.. Enumerable.Range(0, Items).Select(j => -1.5 + (3.0 * j / (Items - 1)))];
        double[] trueSlope = [.. Enumerable.Range(0, Items).Select(_ => 1.2 * Math.Exp(0.3 * NormalDistribution.Standard.Sample(random)))];
        var person = new int[People * Items];
        var item = new int[People * Items];
        var answers = new int[People * Items];
        for (var i = 0; i < People; i++)
        {
            var ability = NormalDistribution.Standard.Sample(random);
            for (var j = 0; j < Items; j++)
            {
                var row = (i * Items) + j;
                (person[row], item[row]) = (i, j);
                answers[row] = random.NextDouble() < 1 / (1 + Math.Exp(-trueSlope[j] * (ability - trueDifficulty[j]))) ? 1 : 0;
            }
        }

        var people = GroupAverageTests.People(person, People);
        var items = GroupIndex.Create(Series.Create(item, name: "item"), [.. Enumerable.Range(0, Items)]);
        var model = new Model();
        var z = model.ParameterBy("ability", new Normal(0, 1), people);
        var slope = model.ParameterBy("slope", new LogNormal(0, 0.5), items);
        var difficulty = model.ParameterBy("difficulty", new Normal(0, 2), items);
        model.Observe("says", new Binomial(Functions.Logistic(slope[items] * (z[people] - difficulty[items]))),
            Response.Bernoulli(answers));
        // Systems round differently, so they get different draws. In 40 runs with other seeds and 1,000 draws, the largest
        // Pareto shape was 0.50, and a warning needs 0.67. With 400 draws a warning needs 0.62, and one run in 40 had one.
        var fit = model.Sample(new NutsOptions(1447) { Chains = 2, Warmup = 200, Draws = 500 }, cancellationToken: Token);
        var terms = model.LogLikelihood(fit, "says", averageOver: "ability", Token);
        Assert.Equal(0, terms.Loo(Token).WarningCount);

        double[][] slopes = [.. Enumerable.Range(0, Items).Select(j => fit["slope"].Draws(j))];
        double[][] difficulties = [.. Enumerable.Range(0, Items).Select(j => fit["difficulty"].Draws(j))];
        var values = Values(terms);
        for (var draw = 0; draw < fit.Chains * fit.Draws; draw += 50)
        {
            for (var i = 0; i < People; i++)
            {
                var row = answers.AsSpan(i * Items, Items);
                var sum = 0.0;
                // 101 points from -7.5 to 7.5.
                for (var k = -50; k <= 50; k++)
                {
                    var x = 0.15 * k;
                    var log = (-0.5 * x * x) - s_logRootTwoPi;
                    for (var j = 0; j < Items; j++)
                    {
                        var logOdds = slopes[j][draw] * (x - difficulties[j][draw]);
                        log -= Math.Log(1 + Math.Exp(row[j] == 1 ? -logOdds : logOdds));
                    }

                    sum += 0.15 * Math.Exp(log);
                }

                Assert.Equal(Math.Log(sum), values[(draw * People) + i], 1e-6);
            }
        }
    }

    public static TheoryData<string, string> Refused => new()
    {
        { "unknown", "no parameter or calculation named 'nothing'" },
        { "single", "'mean' is a single value" },
        { "notNormal", "'effect' does not have a normal prior" },
        { "unused", "No row of 'y' depends on 'spare'" },
        { "someRows", "Row 0 of 'y' does not depend on 'effect'" },
        { "twoGroups", "Row 0 of 'y' depends on more than one value of 'effect'" },
        { "coefficients", "Row 0 of 'y' depends on more than one value of 'beta'" },
        { "otherEffect", "'y' also depends on 'slope', which has separate values for the groups of 'effect'" },
        { "shares", "'y' also depends on 'p', which has separate values for the groups of 'effect'" },
        { "shareScores", "'y' also depends on 'p', which has separate values for the groups of 'effect'" },
        { "nested", "'y' also depends on 'slope', which has separate values for the groups of 'effect'" },
        { "correlated", "'person.slope.effect' has several values for each group: 'person.intercept.z', 'person.slope.z'" },
        { "correlatedMeans", "'y' also depends on 'person.intercept.mean', which has separate values for the groups of 'person.slope.effect'" },
        { "calculation", "'same' does not have a value of its own for each group" },
        { "otherResponse", "Another response, prior or factor of the density also depends on 'effect'" },
        { "otherPrior", "Another response, prior or factor of the density also depends on 'effect'" },
        { "otherFactor", "Another response, prior or factor of the density also depends on 'effect'" },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void AModelThatDoesNotFitIsRefused(string reason, string message)
    {
        var people = People(s_codes, 4);
        double[] x = [-1, 0, 1, 2, 1, 0.5];
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var prior = reason == "notNormal" ? (RealDistribution)new StudentT(4, 0, 1) : new Normal(0, 1);
        var name = reason switch
        {
            "unknown" => "nothing",
            "single" => "mean",
            "unused" => "spare",
            "coefficients" => "beta",
            "correlated" or "correlatedMeans" => "person.slope.effect",
            "calculation" => "same",
            _ => "effect",
        };
        Expr rows;
        if (reason == "coefficients")
        {
            var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Build();
            rows = Functions.Dot(design, model.Coefficients("beta", design.Schema, new Normal(0, 1)));
        }
        else if (reason is "correlated" or "correlatedMeans")
        {
            var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x).Build();
            var spec = new RegressionSpec(design, Response.Gaussian(s_y), Link.Identity).WithVarying(people, design);
            var groupPrior = GaussianGroupPrior.Correlated([new HalfNormal(1), new HalfNormal(1)], CorrelationPrior.Lkj(2));
            var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
            rows = model.GroupEffects("person", spec.Varying[0], groupPrior, beta,
                reason == "correlated" ? GroupCoordinates.StandardNormal : GroupCoordinates.GroupMeans).Contribution;
        }
        else
        {
            var effect = model.ParameterBy("effect", prior, people);
            rows = effect[people];
            switch (reason)
            {
                case "unused":
                    model.ParameterBy("spare", new Normal(0, 1), people);
                    break;
                case "someRows":
                    rows = Functions.Concat(Expr.Constant([0.0, 0.0]), effect[s_codes.AsSpan(2)]);
                    break;
                case "twoGroups":
                    rows += effect[(ReadOnlySpan<int>)[0, 1, 2, 3, 0, 1]];
                    break;
                case "otherEffect":
                    rows += x * model.ParameterBy("slope", new Normal(0, 1), people)[people];
                    break;
                case "shares":
                    rows += model.ProportionsBy("p", new Dirichlet(1, 1), people)[0][people];
                    break;
                case "shareScores":
                    var p = model.ProportionsBy("p", new Dirichlet(1, 1, 1), people);
                    var counts = Response.Multinomial([[1, 2, 0], [0, 1, 0], [0, 1, 2], [1, 1, 0], [0, 0, 1], [0, 1, 1]]);
                    rows += new Multinomial(p, people).LogProbabilities(counts);
                    break;
                case "nested":
                    // Two classes in each of groups 2 and 0.
                    rows += model.Parameter("slope", new Normal(0, 1), new Dimension("class", 5))[(ReadOnlySpan<int>)[0, 1, 2, 3, 4, 0]];
                    break;
                case "calculation":
                    model.Deterministic("same", effect[(ReadOnlySpan<int>)[0, 0, 1]]);
                    break;
                case "otherResponse":
                    model.Observe("second", new Normal(effect, 1), [0.0, 0, 0, 0]);
                    break;
                case "otherPrior":
                    model.Parameter("next", new Normal(effect[1], 1));
                    break;
                case "otherFactor":
                    model.AddLogDensity(-0.5 * Functions.Sum(effect) * Functions.Sum(effect));
                    break;
            }
        }

        model.Observe("y", new Normal(mean + rows, 1), s_y);
        var fit = model.Sample(new NutsOptions(5) { Chains = 1, Warmup = 20, Draws = 4 }, cancellationToken: Token);
        var error = Assert.Throws<ArgumentException>("averageOver", () => model.LogLikelihood(fit, "y", name, Token));
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RowsWithSeveralMeasurementsAreRefused()
    {
        var model = new Model();
        var effect = model.Parameter("effect", new Normal(0, 1), new Dimension("person", 2));
        var correlation = model.CorrelationMatrix("correlation", 2, CorrelationPrior.Lkj(2));
        model.Observe("y", new MultivariateNormal(effect, correlation, 1), new ReadOnlyTensorSpan<double>([0.1, 0.2, 0.3, 0.4], [2, 2]));
        var fit = model.Sample(new NutsOptions(5) { Chains = 1, Warmup = 20, Draws = 4 }, cancellationToken: Token);
        Assert.Throws<ArgumentException>("name", () => model.LogLikelihood(fit, "y", "effect", Token));
    }

    [Fact]
    public void ALikelihoodWithCornersMatchesItsClosedForm()
    {
        // The density of Laplace noise has a corner at zero, so the curve has one at each measurement. A parabola fits it
        // badly, and the sums converge slowly.
        const double Scale = 0.5;
        double[] y = [0.3, -0.4, 1.1, 0.7, 2.0, -1.5];
        int[] person = [0, 0, 0, 1, 1, 2];
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var effect = model.Parameter("effect", new Normal(0, 1), new Dimension("person", 3));
        var noise = new CustomDistribution("Laplace", DistributionSupport.Real, [mean + effect[person]],
            (value, inputs) => (-Functions.Max(value - inputs[0], inputs[0] - value) / Scale) - Math.Log(2 * Scale));
        model.Observe("y", noise, y);
        var fit = model.Sample(new NutsOptions(3) { Chains = 1, Warmup = 200, Draws = 20 }, cancellationToken: Token);
        var values = Values(model.LogLikelihood(fit, "y", averageOver: "effect", Token));
        var means = fit["mean"].Draws();
        for (var draw = 0; draw < means.Length; draw++)
        {
            for (var g = 0; g < 3; g++)
            {
                double[] residuals = [.. y.Where((_, row) => person[row] == g).Select(value => value - means[draw]).Order()];
                // Where the sums converge slowly, the last change can be less than the error. Allow ten times the limit.
                Assert.Equal(LaplaceClosedForm(residuals, Scale), values[(draw * 3) + g], 1e-5);
            }
        }
    }

    // Between two corners the exponent is a + bz - z²/2, so each part of the integral is a difference of normal
    // probabilities.
    private static double LaplaceClosedForm(double[] residuals, double scale)
    {
        double[] corners = [double.NegativeInfinity, .. residuals, double.PositiveInfinity];
        var total = 0.0;
        for (var part = 0; part + 1 < corners.Length; part++)
        {
            var a = (residuals.Take(part).Sum() - residuals.Skip(part).Sum()) / scale;
            var b = (residuals.Length - (2 * part)) / scale;
            var (low, high) = (corners[part] - b, corners[part + 1] - b);
            // Use the lower tail, where a small probability keeps its digits.
            var probability = low > 0
                ? NormalDistribution.Standard.CumulativeProbability(-low) - NormalDistribution.Standard.CumulativeProbability(-high)
                : NormalDistribution.Standard.CumulativeProbability(high) - NormalDistribution.Standard.CumulativeProbability(low);
            total += Math.Exp(a + (b * b / 2)) * probability;
        }

        return Math.Log(total) - (residuals.Length * Math.Log(2 * scale));
    }

    // One reading of zero comes from a precise instrument or a coarse one, with equal chances. The effect starts at zero,
    // in the narrow peak.
    private static (Model Model, Posterior Fit) FitANarrowPeak(double precise) =>
        FitAMixture([(0.5, 0, precise), (0.5, 0, 1)], y: [0], start: 0);

    private static (Model Model, Posterior Fit) FitAMixture((double, double, double)[] parts, double[] y, double start)
    {
        var model = new Model();
        var effect = model.Parameter("effect", new Normal(0, 1), new Dimension("person", 2));
        model.Observe("y", NormalMixture(effect[new int[y.Length]], parts), y);
        var options = new NutsOptions(8) { Chains = 1, Warmup = 1, Draws = 5, InitialStepSize = 1 };
        return (model, model.Sample(options, [[start, 0]], Token));
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.01)]
    public void ANarrowPeakOnAWideOneMatchesItsClosedForm(double precise)
    {
        var (model, fit) = FitANarrowPeak(precise);
        var expected = MixtureClosedForm([(0.5, 0, precise), (0.5, 0, 1)]);
        Assert.All(Values(model.LogLikelihood(fit, "y", "effect", Token)), value => Assert.Equal(expected, value, 1e-6));
    }

    // The wide part is far below the peak but holds as much, so leaving it out would give half of the average.
    [Theory]
    [InlineData(1e-6)]
    [InlineData(1e-11)]
    [InlineData(1e-14)]
    public void APeakTooNarrowForTheWideOneBelowItIsReported(double precise)
    {
        var (model, fit) = FitANarrowPeak(precise);
        // Every step out of the peak is far less likely, so the chain stays there on every system.
        Assert.All(fit["effect"].Draws(0), value => Assert.Equal(0, value));
        var error = Assert.Throws<ArithmeticException>(() => model.LogLikelihood(fit, "y", "effect", Token));
        Assert.Contains("'effect[0]' did not settle at chain 0, draw 0", error.Message, StringComparison.Ordinal);
        Assert.Contains("a narrow peak on top of a much wider one", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ANarrowPeakWithLongTailsIsNoError()
    {
        // The noise is so small that the average is the density of the prior at the reading. The variance of the noise is
        // 3e-8, and changes the logarithm by about 1e-8.
        const double Y = 0.4;
        var model = new Model();
        var effect = model.Parameter("effect", new Normal(0, 1), new Dimension("person", 2));
        model.Observe("y", new StudentT(3, effect[(ReadOnlySpan<int>)[0]], 1e-4), [Y]);
        var fit = model.Sample(new NutsOptions(8) { Chains = 1, Warmup = 100, Draws = 5 }, [[Y, 0]], Token);
        Assert.All(Values(model.LogLikelihood(fit, "y", "effect", Token)),
            value => Assert.Equal((-0.5 * Y * Y) - s_logRootTwoPi, value, 1e-6));
    }

    // An instrument can slip by any whole number of notches. The likelihood is then a row of equal peaks that run into each
    // other, and it ripples by about 1%. The fitted width is close to one, so notches of 0.58 or a half or a quarter of
    // that fit the steps. The sums then see only the tops of the ripple. The other notches fit steps of 0.6.
    [Theory]
    [InlineData(0.58)]
    [InlineData(0.3)]
    [InlineData(0.29)]
    [InlineData(0.15)]
    [InlineData(0.145)]
    public void ARippleThatFitsTheStepsIsNotMissed(double notch)
    {
        var count = (int)Math.Ceiling(9 / notch);
        (double, double, double)[] parts = [.. Enumerable.Range(-count, (2 * count) + 1)
            .Select(slip => (1.0 / ((2 * count) + 1), slip * notch, notch / 2))];
        var model = new Model();
        var effect = model.Parameter("effect", new Normal(0, 1), new Dimension("person", 2));
        model.Observe("y", NormalMixture(effect, parts), [0.0, 0.0]);
        var fit = model.Sample(new NutsOptions(5) { Chains = 1, Warmup = 50, Draws = 10 }, cancellationToken: Token);
        var expected = MixtureClosedForm(parts);
        Assert.All(Values(model.LogLikelihood(fit, "y", "effect", Token)), value => Assert.Equal(expected, value, 1e-6));
    }

    // The prior pulls the wide part toward zero, so its top is halfway to a reading of 1. A search that starts there never
    // meets the narrow peak. A bias moves the narrow peak away from the top of the wide part of the likelihood too.
    [Theory]
    [InlineData(0.02, 0)]
    [InlineData(0.01, 0)]
    [InlineData(0.01, 0.4)]
    [InlineData(0.01, -1.3)]
    [InlineData(0.001, 0)]
    public void ANarrowPeakOnTheSideOfAWideOneMatchesItsClosedForm(double precise, double bias)
    {
        (double, double, double)[] parts = [(0.5, bias, precise), (0.5, 0, 1)];
        var (model, fit) = FitAMixture(parts, y: [1], start: 0.5);
        Assert.Contains(fit["effect"].Draws(0), value => Math.Abs(value - (1 - bias)) > 10 * precise);
        var expected = MixtureClosedForm(parts, 1);
        Assert.All(Values(model.LogLikelihood(fit, "y", "effect", Token)), value => Assert.Equal(expected, value, 1e-6));
    }

    // Six equal readings from a precise instrument are far more likely than from a coarse one with a bias, so the narrow peak
    // holds about a fifth of the average. But the wide peak has fallen to 2e-13 of its height there, and its points stop
    // before that.
    [Fact]
    public void ANarrowPeakAtTheFootOfAWideOneMatchesItsClosedForm()
    {
        (double, double, double)[] parts = [(0.5, 0, 0.01), (0.5, 3.2, 1)];
        double[] y = [1, 1, 1, 1, 1, 1];
        var (model, fit) = FitAMixture(parts, y, start: -1.9);
        Assert.Contains(fit["effect"].Draws(0), value => value < 0);
        var expected = MixtureClosedForm(parts, y);
        Assert.All(Values(model.LogLikelihood(fit, "y", "effect", Token)), value => Assert.Equal(expected, value, 1e-6));
    }

    // Each narrow peak is on its own side of the wide one, and all three hold a lot. Whichever peak is found first, the
    // points have to reach the others.
    [Fact]
    public void NarrowPeaksOnBothSidesOfAWideOneMatchTheirClosedForm()
    {
        (double, double, double)[] parts = [(0.3, 1.1, 0.003), (0.3, -1.6, 0.008), (0.4, 0, 1)];
        var (model, fit) = FitAMixture(parts, y: [0.2], start: 0.15);
        Assert.Contains(fit["effect"].Draws(0), value => value is > -0.7 and < 1.6);
        var expected = MixtureClosedForm(parts, 0.2);
        Assert.All(Values(model.LogLikelihood(fit, "y", "effect", Token)), value => Assert.Equal(expected, value, 1e-6));
    }

    // The narrow peak of this many equal readings is more than exp(709) times as high as the wide one, which is too much
    // for a double. The expected value adds up the number of readings from the precise instrument.
    [Fact]
    public void AVeryHighNarrowPeakMatchesItsClosedForm()
    {
        const int Count = 150;
        const double Bias = -0.3;
        const double Precise = 0.005;
        var y = new double[Count];
        Array.Fill(y, 1);
        var (model, fit) = FitAMixture([(0.5, Bias, Precise), (0.5, 0, 1)], y, start: 1);
        Assert.Contains(fit["effect"].Draws(0), value => value < 1.25);
        var logs = new double[Count + 1];
        var logChoices = 0.0;
        for (var k = 0; k <= Count; k++)
        {
            var own = k / (Precise * Precise);
            var precision = 1 + own + (Count - k);
            // The squared distances from the mean of the effect, weighted by the precisions of the prior and the readings.
            var mean = ((own * (1 - Bias)) + (Count - k)) / precision;
            var squares = (mean * mean) + (own * (1 - Bias - mean) * (1 - Bias - mean)) + ((Count - k) * (1 - mean) * (1 - mean));
            logs[k] = logChoices - (Count * (Math.Log(2) + s_logRootTwoPi)) - (k * Math.Log(Precise)) - (0.5 * (Math.Log(precision) + squares));
            logChoices += Math.Log((double)(Count - k) / (k + 1));
        }

        var expected = logs.Max() + Math.Log(logs.Sum(log => Math.Exp(log - logs.Max())));
        Assert.All(Values(model.LogLikelihood(fit, "y", "effect", Token)), value => Assert.Equal(expected, value, 1e-6));
    }

    [Theory]
    [InlineData(1e-5)]
    [InlineData(1e-11)]
    public void APeakTooNarrowForTheWideOneBesideItIsReported(double precise)
    {
        var (model, fit) = FitAMixture([(0.5, 0, precise), (0.5, 0, 1)], y: [1], start: 0.5);
        var error = Assert.Throws<ArithmeticException>(() => model.LogLikelihood(fit, "y", "effect", Token));
        Assert.Contains("'effect[0]' did not settle at chain 0, draw 0", error.Message, StringComparison.Ordinal);
    }

    // The narrow part holds about a billionth of the average, so leaving it out is right. To add it up would take more
    // steps than the call allows.
    [Fact]
    public void ANarrowPeakThatHoldsAlmostNothingIsNoError()
    {
        (double, double, double)[] parts = [(1e-9, 0, 1e-5), (1 - 1e-9, 0, 1)];
        var (model, fit) = FitAMixture(parts, y: [1], start: 0.5);
        var expected = MixtureClosedForm(parts, 1);
        Assert.All(Values(model.LogLikelihood(fit, "y", "effect", Token)), value => Assert.Equal(expected, value, 1e-6));
    }

    // The narrow peaks are where the effect is the reading less the mean, so they move from draw to draw. Two of the
    // readings of the first person agree and one does not. The second person has no reading from the precise instrument
    // that fits the prior.
    [Fact]
    public void NarrowPeaksThatMoveWithAnotherParameterMatchTheirClosedForm()
    {
        (double, double, double)[] parts = [(0.3, 0, 0.02), (0.7, 0, 1)];
        double[] y = [1, 1.03, -0.5, 9];
        int[] person = [0, 0, 0, 1];
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var effect = model.Parameter("effect", new Normal(0, 1), new Dimension("person", 2));
        model.Observe("y", NormalMixture(mean + effect[person], parts), y);
        var fit = model.Sample(new NutsOptions(5) { Chains = 2, Warmup = 50, Draws = 10 }, cancellationToken: Token);
        var values = Values(model.LogLikelihood(fit, "y", "effect", Token));
        var means = fit["mean"].Draws();
        for (var draw = 0; draw < means.Length; draw++)
        {
            for (var g = 0; g < 2; g++)
            {
                double[] residuals = [.. y.Where((_, row) => person[row] == g).Select(value => value - means[draw])];
                Assert.Equal(MixtureClosedForm(parts, residuals), values[(draw * 2) + g], 1e-6);
            }
        }
    }

    // The tails of a Student t part bend upward, so a parabola through points far from its top does not find the top.
    // The expected value is an integral from a separate program, which spaces its points evenly in asinh((z - 1) / 0.003).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANarrowPartOfAnotherShapeMatchesAnIntegral(bool inOneVector)
    {
        var model = new Model();
        var effect = model.Parameter("effect", new Normal(0, 1), new Dimension("person", 2));
        var center = effect[(ReadOnlySpan<int>)[0]];
        var precise = new StudentT(10, center, 0.003).LogDensities([1.0]) - Math.Log(2);
        var coarse = new Normal(center, 1).LogDensities([1.0]) - Math.Log(2);
        var row = inOneVector ? Functions.LogSumExp(Functions.Concat(precise, coarse)) : Functions.LogAddExp(precise, coarse);
        model.ObserveLogLikelihoods("y", row, LikelihoodKind.Density, [1.0]);
        var options = new NutsOptions(8) { Chains = 1, Warmup = 1, Draws = 5, InitialStepSize = 1 };
        var fit = model.Sample(options, [[0.5, 0]], Token);
        Assert.All(Values(model.LogLikelihood(fit, "y", "effect", Token)), value => Assert.Equal(-1.4660599738, value, 1e-6));
    }

    // Far from its top, a Student t part bends upward. If the top is about halfway between two points, the highest values
    // then fall as slowly as those of a wide part. The expected value is an integral from a separate program, with
    // z = 0.2 + sqrt(2) * 0.001 * tan(theta).
    [Fact]
    public void ANarrowPartWithLongTailsBetweenThePointsMatchesAnIntegral()
    {
        var (model, fit) = FitALongTailedPart(weight: 0.001, scale: 0.001);
        Assert.All(Values(model.LogLikelihood(fit, "y", "effect", Token)), value => Assert.Equal(-1.2651259969, value, 1e-6));
    }

    [Theory]
    [InlineData(1e-5)]
    [InlineData(1e-9)]
    public void ATooNarrowPartWithLongTailsIsReported(double scale)
    {
        var (model, fit) = FitALongTailedPart(weight: 0.5, scale);
        var error = Assert.Throws<ArithmeticException>(() => model.LogLikelihood(fit, "y", "effect", Token));
        Assert.Contains("'effect[0]' did not settle at chain 0, draw 0", error.Message, StringComparison.Ordinal);
    }

    private static (Model Model, Posterior Fit) FitALongTailedPart(double weight, double scale)
    {
        var model = new Model();
        var effect = model.Parameter("effect", new Normal(0, 1), new Dimension("person", 2));
        var center = effect[(ReadOnlySpan<int>)[0]];
        var row = Functions.LogAddExp(new StudentT(2, center - 0.2, scale).LogDensities([0.0]) + Math.Log(weight),
            new Normal(center, 1).LogDensities([0.0]) + Math.Log(1 - weight));
        model.ObserveLogLikelihoods("y", row, LikelihoodKind.Density, [0.0]);
        var options = new NutsOptions(8) { Chains = 1, Warmup = 1, Draws = 5, InitialStepSize = 1 };
        return (model, model.Sample(options, [[0, 0]], Token));
    }

    // The precise part has so little weight that its peak at any one reading holds almost nothing. But where the peaks of
    // several readings overlap, their product is far higher. Such a peak is always too narrow to add up. The distances of
    // the readings from zero are in standard deviations of the precise part.
    [Theory]
    [InlineData(4e-8, 1e-14, new double[] { -3, 3 })]
    [InlineData(1e-7, 1e-13, new double[] { -2.5, 2.5 })]
    [InlineData(1e-9, 1e-14, new double[] { -2, -2, -2, 2.5 })]
    public void PeaksThatMatterOnlyWhereTheyOverlapAreReported(double weight, double precise, double[] distances)
    {
        (double, double, double)[] parts = [(weight, 0, precise), (1 - weight, 0.5, 1)];
        double[] y = [.. distances.Select(distance => distance * precise)];
        var without = MixtureClosedForm([(1 - weight, 0.5, 1)], y);
        Assert.True(MixtureClosedForm(parts, y) - without > 1e-5);
        var (model, fit) = FitAMixture(parts, y, start: -1.0 / 3);
        var error = Assert.Throws<ArithmeticException>(() => model.LogLikelihood(fit, "y", "effect", Token));
        Assert.Contains("'effect[0]' did not settle at chain 0, draw 0", error.Message, StringComparison.Ordinal);
    }

    // Three readings agree and one is far away. The precise part of the far one has values around -1e23 near the others,
    // where only rounding is left of its curve. That must not look like a narrow peak.
    [Fact]
    public void AFarReadingBesideAVeryNarrowPeakIsNoError()
    {
        const double Precise = 1e-12;
        (double, double, double)[] parts = [(1e-5, 0, Precise), (1 - 1e-5, -0.5, 1)];
        var (model, fit) = FitAMixture(parts, y: [0, 0, 0, 0.25], start: 0.5);
        // The three readings come from the precise part, so the effect is zero up to its noise.
        var expected = (3 * (Math.Log(1e-5 / Precise) - s_logRootTwoPi)) + Math.Log(Precise / Math.Sqrt(3))
            + Math.Log(1 - 1e-5) - (0.5 * 0.75 * 0.75) - s_logRootTwoPi;
        Assert.All(Values(model.LogLikelihood(fit, "y", "effect", Token)), value => Assert.Equal(expected, value, 1e-6));
    }

    // The narrow part holds about a billionth of the average, but half of the sum of the first two parts. The order of the
    // parts must not matter. A weight outside the inner sum must count too.
    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(0, 2, 1)]
    [InlineData(1, 0, 2)]
    [InlineData(1, 2, 0)]
    [InlineData(2, 0, 1)]
    [InlineData(2, 1, 0)]
    public void ANarrowPartThatHoldsAlmostNothingIsNoErrorInAnyOrder(int first, int second, int third)
    {
        (double Weight, double Shift, double Deviation)[] parts = [(1e-9, -0.5, 1e-5), (1e-9, 0, 1), (1 - 2e-9, 0, 1)];
        parts = [parts[first], parts[second], parts[third]];
        var expected = MixtureClosedForm(parts, 0);
        var (model, fit) = FitAMixture(parts, y: [0], start: 0);
        Assert.All(Values(model.LogLikelihood(fit, "y", "effect", Token)), value => Assert.Equal(expected, value, 1e-6));

        var weighted = new Model();
        var effect = weighted.Parameter("effect", new Normal(0, 1), new Dimension("person", 2));
        var terms = parts.Select(part => new Normal(effect[(ReadOnlySpan<int>)[0]] + part.Shift, part.Deviation).LogDensities([0.0])).ToArray();
        var inner = Functions.LogAddExp(terms[0] + Math.Log(parts[0].Weight * 1e3), terms[1] + Math.Log(parts[1].Weight * 1e3));
        weighted.ObserveLogLikelihoods("y", Functions.LogAddExp(inner - Math.Log(1e3), terms[2] + Math.Log(parts[2].Weight)),
            LikelihoodKind.Density, [0.0]);
        var options = new NutsOptions(8) { Chains = 1, Warmup = 1, Draws = 5, InitialStepSize = 1 };
        fit = weighted.Sample(options, [[0, 0]], Token);
        Assert.All(Values(weighted.LogLikelihood(fit, "y", "effect", Token)), value => Assert.Equal(expected, value, 1e-6));
    }

    // Each part has a weight, a shift from the center and a standard deviation.
    private static CustomDistribution NormalMixture(Expr center, (double Weight, double Shift, double Deviation)[] parts) =>
        new("mixture", DistributionSupport.Real, [center], (y, inputs) => parts.Select(part =>
        {
            var z = (y - inputs[0] - part.Shift) / part.Deviation;
            return (-0.5 * z * z) + (Math.Log(part.Weight / part.Deviation) - s_logRootTwoPi);
        }).Aggregate(Functions.LogAddExp));

    // The logarithm of the density of one group, for readings less the mean. No reading means a single one of zero.
    // Suppose we knew which part each reading comes from. The effect has a standard normal prior, so its precision is then
    // one plus the sum of theirs, and the average is a normal integral. This adds up every choice of parts.
    private static double MixtureClosedForm((double Weight, double Shift, double Deviation)[] parts, params double[] y)
    {
        y = y.Length == 0 ? [0] : y;
        return Math.Log(Choose(0, 0, 1, 0, 0));

        double Choose(int row, double logScale, double precision, double sum, double squares) => row == y.Length
            ? Math.Exp(logScale - (0.5 * (squares - (sum * sum / precision)))) / Math.Sqrt(precision)
            : parts.Sum(part =>
            {
                var (value, own) = (y[row] - part.Shift, 1 / (part.Deviation * part.Deviation));
                return Choose(row + 1, logScale + Math.Log(part.Weight / part.Deviation) - s_logRootTwoPi, precision + own,
                    sum + (own * value), squares + (own * value * value));
            });
    }

    [Fact]
    public void AJumpInTheLikelihoodIsReported()
    {
        // The density of a value within one unit of the center is one half, and zero elsewhere.
        var model = new Model();
        var effect = model.Parameter("effect", new Normal(0, 1), new Dimension("person", 2));
        var box = new CustomDistribution("Box", DistributionSupport.Real, [effect],
            (y, inputs) => Functions.Log(Functions.Max(0, Functions.Min(1, 1e12 * (1 - Functions.Max(y - inputs[0], inputs[0] - y))))) - Math.Log(2));
        model.Observe("y", box, [0.1, -0.2]);
        var fit = model.Sample(new NutsOptions(5) { Chains = 1, Warmup = 20, Draws = 2 }, cancellationToken: Token);
        var error = Assert.Throws<ArithmeticException>(() => model.LogLikelihood(fit, "y", "effect", Token));
        Assert.Contains("'effect[0]' did not settle at chain 0, draw 0", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ACanceledCallThrowsTheCallersToken()
    {
        var model = new Model();
        var effect = model.Parameter("effect", new Normal(0, 1), new Dimension("person", 2));
        model.Observe("y", new Normal(effect, 1), [0.1, -0.2]);
        var fit = model.Sample(new NutsOptions(5) { Chains = 1, Warmup = 20, Draws = 4 }, cancellationToken: Token);
        using var source = new CancellationTokenSource();
        source.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => model.LogLikelihood(fit, "y", "effect", source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
    }

    [Fact]
    public void EachSplitAffectsOnlyItsOwnAndLaterSharesOfOneGroup()
    {
        var splits = new Expr(Operation.Parameter, 4);
        var shares = new Expr(Operation.LogProportions, 6, splits);
        var order = CompiledModel.Order([shares]);
        const int many = ElementDependencies.Several;
        const int none = ElementDependencies.None;
        Assert.Equal([0, many, many, 2, many, many], ElementDependencies.Sources(order, 0)[shares]);

        // Group 0 uses its first share. Group 1 uses its second share, which also depends on its first split.
        var users = ElementDependencies.Users(order, shares, [0, none, none, none, 1, none]);
        Assert.Equal([0, none, 1, 1], users[splits]);
    }

    [Fact]
    public void EachMultinomialRowReadsItsOwnSharesWithPositiveCounts()
    {
        var shares = new Expr(Operation.Parameter, 4);
        var rows = new Expr(Operation.MultinomialOfLog, 2, shares, data: [0, 0], indices: [0, 3, 2, 0]);
        var order = CompiledModel.Order([rows]);
        const int none = ElementDependencies.None;
        Assert.Equal([1, 2], ElementDependencies.Sources(order, 0)[rows]);
        Assert.Equal([none, 0, 1, none], ElementDependencies.Users(order, rows, [0, 1])[shares]);
        Assert.False(ElementDependencies.ReadsInfinity(rows, 0, [double.NegativeInfinity, 0, double.NegativeInfinity, 0], []));
        Assert.True(ElementDependencies.ReadsInfinity(rows, 1, [double.NegativeInfinity, 0, double.NegativeInfinity, 0], []));
    }

    [Fact]
    public void EveryOperationSaysHowItReadsItsOperands()
    {
        var parameter = new Expr(Operation.Parameter, 1);
        var one = Expr.Constant(1);
        foreach (var operation in Enum.GetValues<Operation>())
        {
            var right = Expr.Join(one, Expr.Join(one, one));
            var length = operation switch
            {
                Operation.Concat => 4,
                Operation.LogProportions or Operation.ZeroSum => 2,
                _ => 1,
            };
            // The indices of a multinomial are counts.
            int[] indices = operation is Operation.Multinomial or Operation.MultinomialOfLog ? [1] : [0, 0, 0];
            var node = operation is Operation.Parameter or Operation.Fitted or Operation.Constant or Operation.PredictiveNormal
                ? new Expr(operation, 1, offset: 5)
                : operation == Operation.Categorical ? new Categorical(parameter, one).LogTerms([0])
                : new Expr(operation, length, parameter, right, data: [1], indices: indices);
            var sources = ElementDependencies.Sources(CompiledModel.Order([node]), 0);
            Assert.Equal(node.Left is not null, sources.TryGetValue(node, out var elements));
            Assert.Equal(node.Left is null ? ElementDependencies.None : 0, elements?[0] ?? ElementDependencies.None);
        }
    }

    [Fact]
    public void ARunningTotalReadsNoLaterElement()
    {
        var parameter = new Expr(Operation.Parameter, 3);
        var totals = Functions.CumulativeSum(parameter);
        var order = CompiledModel.Order([totals]);

        Assert.Equal([0, ElementDependencies.Several, ElementDependencies.Several],
            ElementDependencies.Sources(order, 0)[totals]);
        Assert.Equal([ElementDependencies.Several, 7, ElementDependencies.None],
            ElementDependencies.Users(order, totals, [5, 7, ElementDependencies.None])[parameter]);
    }

    // One part of the library finds the elements that a result depends on. Another finds an infinity that an element depends
    // on. A difference between them would accept an overflow or refuse a valid result.
    [Fact]
    public void AnElementReadsAnInfinityOnlyWhereItDependsOnIt()
    {
        var one = new Expr(Operation.Parameter, 1);
        var two = new Expr(Operation.Parameter, 2, offset: 1);
        var three = new Expr(Operation.Parameter, 3, offset: 3);
        var four = new Expr(Operation.Parameter, 4, offset: 6);
        var other = new Expr(Operation.Parameter, 3, offset: 10);
        Expr[] nodes =
        [
            new(Operation.Max, 3, three, other), new(Operation.Max, 3, three, one), new(Operation.Exp, 3, three),
            new(Operation.LogSumExp, 1, three), new(Operation.Dot, 2, three, data: [1, 0, 0, 2, 3, 4]),
            new(Operation.Dot, 3, three, data: [1, 0, 2, 0, 0, 3, 4, 5, 0]),
            new(Operation.Multinomial, 2, three, data: [0, 0], indices: [0, 3, 1, 2, 0, 0]),
            new(Operation.MultinomialOfLog, 2, three, data: [0, 0], indices: [0, 3, 1, 2, 0, 0]),
            new(Operation.MultinomialOfLog, 2, four, data: [0, 0], indices: [0, 3, 2, 0]),
            new Categorical(one, three, other, one).LogTerms([0, 1, 2]),
            new(Operation.LogProportions, 3, two), new(Operation.LogProportions, 6, four),
            new(Operation.ZeroSum, 3, two), new(Operation.ZeroSum, 6, four),
            new(Operation.Gather, 2, three, indices: [2, 0]), new(Operation.CumulativeSum, 3, three), Expr.Join(two, three),
            new(Operation.Thresholds, 6, two, four),
            new(Operation.OrderedLogistic, 2, two, three, indices: [-1, 0, 1, -1, 2, -1]),
            new(Operation.MultivariateNormal, 2, four, three, indices: [0, -1, 1, 3]),
            new(Operation.MultivariateNormal, 2, two, three, indices: [0, 0, -1, 1]),
            new(Operation.GammaLog, 3, three, Expr.Join(one, other)),
            new(Operation.StudentT, 3, three, Expr.Join(other, Expr.Join(one, three))),
        ];
        foreach (var node in nodes)
        {
            Expr[] inputs = [.. Inputs(node.Left!), .. node.Right is { } right ? Inputs(right) : []];
            for (var element = 0; element < node.Length; element++)
            {
                var labels = new int[node.Length];
                Array.Fill(labels, ElementDependencies.None);
                labels[element] = 0;
                var users = ElementDependencies.Users(CompiledModel.Order([node]), node, labels);
                foreach (var input in inputs.Distinct())
                {
                    for (var i = 0; i < input.Length; i++)
                    {
                        var values = Array.ConvertAll(inputs, x => new double[x.Length]);
                        foreach (var (x, value) in inputs.Zip(values))
                        {
                            value[i % x.Length] = ReferenceEquals(x, input) ? double.NegativeInfinity : 0;
                        }

                        double[] all = [.. values.SelectMany(value => value)];
                        var reads = ElementDependencies.ReadsInfinity(node, element, all.AsSpan(0, node.Left!.Length),
                            all.AsSpan(node.Left.Length));
                        Assert.True(users[input][i] == 0 == reads,
                            $"{node.Operation}, element {element}, input of length {input.Length}, position {i}");
                    }
                }
            }
        }

        static IEnumerable<Expr> Inputs(Expr operand) =>
            operand.Operation == Operation.Concat ? Inputs(operand.Left!).Concat(Inputs(operand.Right!)) : [operand];
    }

    private static double[] Values(PointwiseLogLikelihood terms)
    {
        var values = new double[terms.Source.Chains * terms.Source.Draws * terms.Units.Count];
        terms.AsTensorSpan().FlattenTo(values);
        return values;
    }
}
