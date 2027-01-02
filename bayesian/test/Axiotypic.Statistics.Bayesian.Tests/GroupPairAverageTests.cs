// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>
/// Checks the likelihood of a whole group, averaged over the level and the slope that a new group could have. The expected
/// values are the multivariate normal formula, other closed forms and sums on a dense fixed grid.
/// </summary>
public sealed class GroupPairAverageTests
{
    private static readonly double s_logTwoPi = Math.Log(2 * Math.PI);

    // Four measurements of group 2, three of group 0 and one of group 1. Group 3 has none.
    private static readonly int[] s_codes = [2, 0, 2, 1, 0, 2, 0, 2];
    private static readonly double[] s_x = [-1, -1, 0, 0.5, 0, 1, 2, 3];
    private static readonly double[] s_y = [0.4, -0.3, 1.1, 0.2, -1.1, 1.9, -2.2, 3.4];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GroupIndex<int> People(int[] codes, int count) =>
        GroupIndex.Create(Series.Create(codes, name: "person"), [.. Enumerable.Range(0, count)]);

    public static TheoryData<string, double> NormalModels
    {
        get
        {
            var data = new TheoryData<string, double>();
            foreach (var form in (string[])["conditional", "reversed", "standard", "matrix"])
            {
                foreach (var correlation in (double[])[-0.9, 0, 0.9])
                {
                    data.Add(form, correlation);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(NormalModels))]
    public void ANormalModelMatchesTheMultivariateNormalFormula(string form, double correlation)
    {
        var people = People(s_codes, 4);
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var trend = model.Parameter("trend", new Normal(0, 1));
        var sigma = model.Parameter("sigma", new HalfNormal(1));
        var levelScale = model.Parameter("levelScale", new HalfNormal(1));
        var slopeScale = model.Parameter("slopeScale", new HalfNormal(0.5));
        var root = Math.Sqrt(1 - (correlation * correlation));
        Expr level;
        Expr slope;
        switch (form)
        {
            case "conditional":
                level = model.ParameterBy("level", new Normal(0, levelScale), people);
                slope = model.ParameterBy("slope", new Normal(correlation * slopeScale / levelScale * level, root * slopeScale), people);
                break;
            case "reversed":
                slope = model.ParameterBy("slope", new Normal(0, slopeScale), people);
                level = model.ParameterBy("level", new Normal(correlation * levelScale / slopeScale * slope, root * levelScale), people);
                break;
            default:
                var first = model.ParameterBy("first", new Normal(0, 1), people);
                var second = model.ParameterBy("second", new Normal(0, 1), people);
                level = model.Deterministic("level", levelScale * first);
                slope = model.Deterministic("slope", slopeScale * ((correlation * first) + (root * second)));
                break;
        }

        // A zero in the matrix would leave its row without a slope.
        var deviations = form == "matrix"
            ? Functions.Dot(Columns(row => 1), level) + Functions.Dot(Columns(row => s_x[row] == 0 ? 1e-9 : s_x[row]), slope)
            : level[people] + (s_x * slope[people]);
        model.Observe("y", new Normal(mean + (trend * s_x) + deviations, sigma), s_y);
        var fit = model.Sample(new NutsOptions(1598) { Chains = 2, Warmup = 100, Draws = 20 },
            cancellationToken: Token);
        var terms = model.LogLikelihood(fit, "y", averageOver: ["level", "slope"], cancellationToken: Token);
        Assert.Equal(LikelihoodKind.Density, terms.Kind);
        CheckNormal(terms, fit, "levelScale", "slopeScale", _ => correlation);
    }

    [Theory]
    [InlineData(GroupCoordinates.StandardNormal, true)]
    [InlineData(GroupCoordinates.StandardNormal, false)]
    [InlineData(GroupCoordinates.GroupMeans, true)]
    [InlineData(GroupCoordinates.GroupMeans, false)]
    public void GroupEffectsMatchTheMultivariateNormalFormula(GroupCoordinates coordinates, bool correlated)
    {
        var people = People(s_codes, 4);
        var model = new Model();
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", s_x).Build();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var sigma = model.Parameter("sigma", new HalfNormal(1));
        var spec = new RegressionSpec(design, Response.Gaussian(s_y), Link.Identity)
            .WithVarying(people, design, correlated ? Covariance.Unstructured : Covariance.Diagonal);
        var prior = correlated ? GaussianGroupPrior.Correlated([new HalfNormal(1), new HalfNormal(0.5)], CorrelationPrior.Lkj(1))
            : GaussianGroupPrior.Diagonal(new HalfNormal(1), new HalfNormal(0.5));
        var effects = model.GroupEffects("person", spec.Varying[0], prior, beta, coordinates);
        model.Observe("y", spec, beta, standardDeviation: sigma, varying: [effects]);
        model.Deterministic("mean", beta.Values[0]);
        model.Deterministic("trend", beta.Values[1]);
        var fit = model.Sample(new NutsOptions(1599) { Chains = 2, Warmup = 100, Draws = 20 },
            cancellationToken: Token);
        var correlations = correlated ? fit["person.correlation"].Draws() : new double[40];
        // The order of the names changes only rounding.
        foreach (var names in (string[][])[["person.intercept.effect", "person.slope.effect"],
            ["person.slope.effect", "person.intercept.effect"]])
        {
            var terms = model.LogLikelihood(fit, "y", names, cancellationToken: Token);
            CheckNormal(terms, fit, "person.intercept.scale", "person.slope.scale", draw => correlations[draw]);
        }
    }

    private static void CheckNormal(PointwiseLogLikelihood terms, Posterior fit, string levelScale, string slopeScale,
        Func<int, double> correlation)
    {
        Assert.Equal([2, 0, 1], terms.Units);
        var (means, trends, sigmas) = (fit["mean"].Draws(), fit["trend"].Draws(), fit["sigma"].Draws());
        var (levelScales, slopeScales) = (fit[levelScale].Draws(), fit[slopeScale].Draws());
        var values = Values(terms);
        Assert.Equal(3 * means.Length, values.Length);
        for (var draw = 0; draw < means.Length; draw++)
        {
            for (var g = 0; g < 3; g++)
            {
                int[] rows = [.. Enumerable.Range(0, s_y.Length).Where(row => s_codes[row] == terms.Units[g])];
                double[] x = [.. rows.Select(row => s_x[row])];
                double[] residuals = [.. rows.Select(row => s_y[row] - means[draw] - (trends[draw] * s_x[row]))];
                var expected = MultivariateNormal(residuals, x, levelScales[draw], slopeScales[draw], correlation(draw), sigmas[draw]);
                Assert.Equal(expected, values[(draw * 3) + g], 1e-6);
            }
        }
    }

    // The rows of a group are normal with covariance τ₀² + ρ τ₀ τ₁ (x + x') + τ₁² x x', and σ² more on the diagonal.
    private static double MultivariateNormal(double[] residuals, double[] x, double level, double slope, double correlation,
        double sigma)
    {
        var n = residuals.Length;
        var factor = new double[n][];
        var solved = new double[n];
        var log = -0.5 * n * s_logTwoPi;
        for (var i = 0; i < n; i++)
        {
            factor[i] = new double[i + 1];
            for (var j = 0; j <= i; j++)
            {
                var value = (level * level) + (correlation * level * slope * (x[i] + x[j])) + (slope * slope * x[i] * x[j])
                    + (i == j ? sigma * sigma : 0);
                for (var k = 0; k < j; k++)
                {
                    value -= factor[i][k] * factor[j][k];
                }

                factor[i][j] = i == j ? Math.Sqrt(value) : value / factor[j][j];
            }

            solved[i] = residuals[i];
            for (var k = 0; k < i; k++)
            {
                solved[i] -= factor[i][k] * solved[k];
            }

            solved[i] /= factor[i][i];
            log -= Math.Log(factor[i][i]) + (0.5 * solved[i] * solved[i]);
        }

        return log;
    }

    private static System.Numerics.Tensors.ReadOnlyTensorSpan<double> Columns(Func<int, double> value)
    {
        var matrix = new double[s_codes.Length * 4];
        for (var row = 0; row < s_codes.Length; row++)
        {
            matrix[(row * 4) + s_codes[row]] = value(row);
        }

        return new(matrix, [s_codes.Length, 4]);
    }

    // Groups 0 to 7 have one row and groups 8 and 9 have 50. The others have 2 to 15. The rows are not in order of group.
    private static (int[] Group, double[] X, int[] Count) Counts()
    {
        const int Trials = 10;
        var random = new Philox(1598);
        var rows = new List<(int Group, double X, int Count)>();
        for (var g = 0; g < 24; g++)
        {
            var count = g < 8 ? 1 : g < 10 ? 50 : g - 8;
            var level = 1.2 * NormalDistribution.Standard.Sample(random);
            var slope = (0.8 * NormalDistribution.Standard.Sample(random)) - (0.3 * level);
            for (var i = 0; i < count; i++)
            {
                var x = count == 1 ? NormalDistribution.Standard.Sample(random) : -1 + (2.0 * i / (count - 1));
                var chance = 1 / (1 + Math.Exp(-level - (slope * x)));
                rows.Add((g, x, Enumerable.Range(0, Trials).Count(_ => random.NextDouble() < chance)));
            }
        }

        var order = rows.Select((row, i) => (row, Key: i * 37 % rows.Count)).OrderBy(pair => pair.Key).Select(pair => pair.row).ToArray();
        return ([.. order.Select(row => row.Group)], [.. order.Select(row => row.X)], [.. order.Select(row => row.Count)]);
    }

    [Theory]
    [InlineData(-0.9)]
    [InlineData(0)]
    [InlineData(0.9)]
    [Trait("Tier", "Slow")]
    public void ABetaBinomialModelMatchesADenseGrid(double correlation)
    {
        const int Trials = 10;
        var (group, x, count) = Counts();
        var people = People(group, 24);
        var model = new Model();
        var concentration = model.Parameter("concentration", new LogNormal(Math.Log(10), 0.5));
        var levelScale = model.Parameter("levelScale", new LogNormal(0, 0.3));
        var slopeScale = model.Parameter("slopeScale", new LogNormal(-0.5, 0.3));
        var root = Math.Sqrt(1 - (correlation * correlation));
        var level = model.ParameterBy("level", new Normal(0, levelScale), people);
        var slope = model.ParameterBy("slope", new Normal(correlation * slopeScale / levelScale * level, root * slopeScale), people);
        var chance = Functions.Logistic(level[people] + (x * slope[people]));
        int[] trials = [.. Enumerable.Repeat(Trials, count.Length)];
        model.Observe("y", BetaBinomial.FromMeanAndConcentration(chance, concentration), Response.Binomial(count, trials));
        var fit = model.Sample(new NutsOptions(1600) { Chains = 1, Warmup = 100, Draws = 2 },
            cancellationToken: Token);
        var terms = model.LogLikelihood(fit, "y", ["level", "slope"], workers: 2, Token);
        Assert.Equal(LikelihoodKind.Probability, terms.Kind);
        Assert.Equal(24, terms.Units.Count);
        var values = Values(terms);
        int[][] rowsOf = [.. terms.Units.Select(unit => Enumerable.Range(0, group.Length).Where(row => group[row] == unit).ToArray())];
        Assert.Equal(1, rowsOf.Min(rows => rows.Length));
        Assert.Equal(50, rowsOf.Max(rows => rows.Length));
        for (var draw = 0; draw < fit.Draws; draw++)
        {
            var k = fit["concentration"].Draws()[draw];
            var (s0, s1) = (fit["levelScale"].Draws()[draw], fit["slopeScale"].Draws()[draw]);
            Parallel.For(0, rowsOf.Length, g =>
            {
                // 461 points from -8 to 8 in each direction. A grid that ends at 6 is too small, because the level and slope of
                // some people do not fit a strong correlation. Twice this step is too wide for the people with 50 rows. Its
                // error can then reach 4e-4.
                const double Step = 0.035;
                var sum = 0.0;
                for (var i = -230; i <= 230; i++)
                {
                    for (var j = -230; j <= 230; j++)
                    {
                        var (a, b) = (Step * i, Step * j);
                        var (u, v) = (s0 * a, s1 * ((correlation * a) + (root * b)));
                        var product = Math.Exp(-0.5 * ((a * a) + (b * b))) / (2 * Math.PI) * Step * Step;
                        foreach (var row in rowsOf[g])
                        {
                            var p = 1 / (1 + Math.Exp(-u - (v * x[row])));
                            product *= BetaBinomialProbability(count[row], Trials, k * p, k * (1 - p));
                        }

                        sum += product;
                    }
                }

                Assert.Equal(Math.Log(sum), values[(draw * rowsOf.Length) + g], 1e-6);
            });
        }
    }

    // The chance of a given order of answers is a product, because each success adds one to the first shape and each failure
    // adds one to the second. Every order has the same chance.
    private static double BetaBinomialProbability(int successes, int trials, double first, double second)
    {
        var probability = 1.0;
        for (var i = 0; i < trials; i++)
        {
            var next = i < successes ? (first + i) * (trials - i) / (i + 1) : second + i - successes;
            probability *= next / (first + second + i);
        }

        return probability;
    }

    // With 30 questions there are as many thresholds and gaps as rows, and with 50 as many thresholds. They must not look
    // like one for each row, because the calculation runs the rows in blocks. People share questions. Otherwise a new person
    // would need new thresholds too.
    [Theory]
    [InlineData(30)]
    [InlineData(50)]
    public void OrderedAnswersMatchADenseGrid(int questionCount)
    {
        const int Rows = 150;
        const int PeopleCount = 25;
        string[] labels = ["never", "sometimes", "often", "always"];
        int[] person = [.. Enumerable.Range(0, Rows).Select(row => row % PeopleCount)];
        int[] question = [.. Enumerable.Range(0, Rows).Select(row => (row + (row / PeopleCount)) * 7 % questionCount)];
        double[] x = [.. Enumerable.Range(0, Rows).Select(row => (row / PeopleCount / 2.5) - 1)];
        int[] answer = [.. Enumerable.Range(0, Rows).Select(row => row * row % 11 % 4)];
        var people = People(person, PeopleCount);
        var questions = GroupIndex.Create(Series.Create(question, name: "question"), [.. Enumerable.Range(0, questionCount)]);
        var model = new Model();
        var level = model.ParameterBy("level", new Normal(0, 0.9), people);
        var slope = model.ParameterBy("slope", new Normal(-0.3 * level, 0.6), people);
        var cut = model.Thresholds("cut", labels, new Normal(-1, 1), new HalfNormal(1), questions);
        model.Observe("y", new OrderedLogistic(level[people] + (x * slope[people]), cut[questions]),
            new OrderedAnswers(labels, [.. answer.Select(i => labels[i])]));
        var fit = model.Sample(new NutsOptions(1610) { Chains = 1, Warmup = 100, Draws = 2 }, cancellationToken: Token);
        var values = Values(model.LogLikelihood(fit, "y", ["level", "slope"], workers: 2, Token));
        for (var draw = 0; draw < fit.Draws; draw++)
        {
            double[] cuts = [.. Enumerable.Range(0, 3 * questionCount).Select(k => fit["cut"].Draws(k)[draw])];
            for (var g = 0; g < PeopleCount; g++)
            {
                const double Step = 0.1;
                var sum = 0.0;
                for (var i = -70; i <= 70; i++)
                {
                    for (var j = -70; j <= 70; j++)
                    {
                        var (a, b) = (Step * i, Step * j);
                        var product = Math.Exp(-0.5 * ((a * a) + (b * b))) / (2 * Math.PI) * Step * Step;
                        for (var row = g; row < Rows; row += PeopleCount)
                        {
                            var center = (0.9 * a) + (x[row] * ((-0.27 * a) + (0.6 * b)));
                            product *= AtMost(row, answer[row], center) - AtMost(row, answer[row] - 1, center);
                        }

                        sum += product;
                    }
                }

                Assert.Equal(Math.Log(sum), values[(draw * PeopleCount) + g], 1e-6);
            }

            // The chance of this answer or a lower one.
            double AtMost(int row, int position, double center) => position < 0 ? 0 : position == 3 ? 1
                : 1 / (1 + Math.Exp(center - cuts[(3 * question[row]) + position]));
        }
    }

    // Some measurements are only known to lie in a range, and the others are exact. Or the study leaves out every value below a
    // limit, so each density is divided by the probability of a value above it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LimitedMeasurementsMatchADenseGrid(bool truncated)
    {
        const double Sigma = 0.7;
        const double Limit = -0.5;
        int[] person = [0, 1, 0, 2, 1, 0, 2];
        double[] x = [-1, 0.5, 0, 1, -0.5, 1, 2];
        double[] exact = [0.4, 0.1, -0.2, 1.3, 0.9, 1.6, 0.2];
        ValueRange[] ranges = [ValueRange.Exactly(0.4), ValueRange.Above(1), new ValueRange(-0.5, 0.5), ValueRange.Below(-1),
            ValueRange.Exactly(0.9), ValueRange.Above(2), new ValueRange(1, 1.5)];
        var people = People(person, 3);
        var model = new Model();
        var level = model.ParameterBy("level", new Normal(0, 0.9), people);
        var slope = model.ParameterBy("slope", new Normal(-0.3 * level, 0.6), people);
        var noise = new Normal(level[people] + (x * slope[people]), Sigma);
        if (truncated)
        {
            model.Observe("y", new Truncated(noise, lower: Limit), exact);
        }
        else
        {
            model.Observe("y", noise, ranges);
        }

        var fit = model.Sample(new NutsOptions(1616) { Chains = 1, Warmup = 50, Draws = 2 }, cancellationToken: Token);
        var terms = model.LogLikelihood(fit, "y", ["level", "slope"], cancellationToken: Token);
        Assert.Equal(truncated ? LikelihoodKind.Density : LikelihoodKind.Censored, terms.Kind);
        var values = Values(terms);
        for (var g = 0; g < 3; g++)
        {
            const double Step = 0.05;
            var sum = 0.0;
            for (var i = -160; i <= 160; i++)
            {
                for (var j = -160; j <= 160; j++)
                {
                    var (a, b) = (Step * i, Step * j);
                    var product = Math.Exp(-0.5 * ((a * a) + (b * b))) / (2 * Math.PI) * Step * Step;
                    for (var row = 0; row < person.Length; row++)
                    {
                        if (person[row] == people.Codes[Array.IndexOf(person, terms.Units[g])])
                        {
                            product *= Likelihood(row, (0.9 * a) + (x[row] * ((-0.27 * a) + (0.6 * b))));
                        }
                    }

                    sum += product;
                }
            }

            // No parameter is common to the groups, so every draw has the same average.
            Assert.Equal(Math.Log(sum), values[g], 1e-6);
            Assert.Equal(Math.Log(sum), values[3 + g], 1e-6);
        }

        double Likelihood(int row, double center)
        {
            var isExact = truncated || ranges[row].Lower == ranges[row].Upper;
            var z = (exact[row] - center) / Sigma;
            var density = Math.Exp(-0.5 * ((z * z) + s_logTwoPi)) / Sigma;
            return !isExact ? Between(ranges[row].Lower, ranges[row].Upper, center)
                : truncated ? density / Between(Limit, double.PositiveInfinity, center) : density;
        }

        static double Between(double lower, double upper, double center) => lower == double.NegativeInfinity
            ? NormalDistribution.Standard.CumulativeProbability((upper - center) / Sigma)
            : NormalDistribution.Standard.CumulativeProbability((center - lower) / Sigma)
                - (upper == double.PositiveInfinity ? 0 : NormalDistribution.Standard.CumulativeProbability((center - upper) / Sigma));
    }

    // A number that is too large for a double is not a probability of zero, but a log-sum would leave it out without an error.
    // Here that happens where the effects of the second group are large, and its rows are in the second block. Another part of
    // the density uses the same number and must not hide it.
    [Theory]
    [InlineData("sum", "level")]
    [InlineData("sum", "level", "slope")]
    [InlineData("exponential", "level")]
    [InlineData("exponential", "level", "slope")]
    public void AnOverflowInALogSumIsNotAZero(string kind, params string[] averageOver)
    {
        ArgumentNullException.ThrowIfNull(averageOver);
        int[] person = [.. Enumerable.Repeat(0, 128), 1, 1];
        var people = People(person, 2);
        var model = new Model();
        var level = model.ParameterBy("level", new Normal(0, 1), people);
        var center = averageOver.Length == 1 ? level[people]
            : level[people] + model.ParameterBy("slope", new Normal(0, 1), people)[people];
        var isSecond = Expr.Constant([.. person.Select(p => (double)p)]);
        var noise = new CustomDistribution("Overflow", DistributionSupport.Real, [center, isSecond], (y, inputs) =>
        {
            var x = inputs[0] * inputs[1];
            var small = kind == "sum" ? (-1.1e308 * Functions.Logistic(x)) - 1e308 : -Functions.Exp(709 + x);
            return Functions.LogAddExp(small, -0.5 * (y - inputs[0]) * (y - inputs[0])) + Functions.Max(small, -1);
        });
        model.Observe("y", noise, [.. person.Select((_, row) => (row % 5 / 5.0) - 0.4)]);
        var fit = model.Sample(new NutsOptions(1617) { Chains = 1, Warmup = 50, Draws = 2 }, cancellationToken: Token);
        var error = Assert.Throws<ArithmeticException>(() => model.LogLikelihood(fit, "y", averageOver, cancellationToken: Token));
        Assert.Contains("'level[1]'", error.Message, StringComparison.Ordinal);
    }

    // Each row comes from one of two distributions, and the other has a probability of exactly zero. The rows need two blocks,
    // and both blocks have rows of both kinds.
    [Fact]
    public void AProbabilityOfZeroIsNoOverflow()
    {
        const int Rows = 150;
        int[] person = [.. Enumerable.Range(0, Rows).Select(row => row / 3)];
        double[] x = [.. Enumerable.Range(0, Rows).Select(row => (row % 3) - 0.8)];
        double[] y = [.. Enumerable.Range(0, Rows).Select(row => (row * row % 17 / 8.0) - 1)];
        double[] narrow = [.. person.Select(p => p % 2 == 0 ? 1.0 : 0)];
        double[] wide = [.. narrow.Select(p => 1 - p)];
        var people = People(person, 50);
        var model = new Model();
        var level = model.ParameterBy("level", new Normal(0, 0.9), people);
        var slope = model.ParameterBy("slope", new Normal(0, 0.6), people);
        var noise = new CustomDistribution("Mixture", DistributionSupport.Real,
            [level[people] + (x * slope[people]), Expr.Constant(narrow), Expr.Constant(wide)], (y, inputs) =>
            Functions.LogAddExp(Term(inputs[1], y - inputs[0], 0.5), Term(inputs[2], y - inputs[0], 2)));
        model.Observe("y", noise, y);
        var fit = model.Sample(new NutsOptions(1618) { Chains = 1, Warmup = 50, Draws = 1 }, cancellationToken: Token);
        var values = Values(model.LogLikelihood(fit, "y", ["level", "slope"], cancellationToken: Token));
        for (var g = 0; g < 50; g++)
        {
            var expected = MultivariateNormal(y[(3 * g)..((3 * g) + 3)], x[(3 * g)..((3 * g) + 3)], 0.9, 0.6, 0, g % 2 == 0 ? 0.5 : 2);
            Assert.Equal(expected, values[g], 1e-6);
        }

        static Expr Term(Expr probability, Expr residual, double sigma) => Functions.Log(probability)
            - (0.5 * residual * residual / (sigma * sigma)) - Math.Log(sigma) - (0.5 * s_logTwoPi);
    }

    // A person answers yes where a normal value with standard deviation 1 falls below the row's input. With one row per
    // person, the input is normal too.
    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    public void ANormalProbabilityMatchesTheClosedForm(double scale)
    {
        double[] x = [-2, -0.5, 0, 1, 3];
        var people = People([0, 1, 2, 3, 4], 5);
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        var level = model.ParameterBy("level", new Normal(0, scale), people);
        var slope = model.ParameterBy("slope", new Normal(-0.3 * level, 0.4 * scale), people);
        model.Observe("y", new Binomial(Functions.Phi(mean + level[people] + (x * slope[people]))), Response.Bernoulli([1, 1, 1, 1, 1]));
        var fit = model.Sample(new NutsOptions(1601) { Chains = 1, Warmup = 200, Draws = 50, TargetAcceptance = 0.9 },
            cancellationToken: Token);
        var values = Values(model.LogLikelihood(fit, "y", ["level", "slope"], cancellationToken: Token));
        var means = fit["mean"].Draws();
        for (var draw = 0; draw < means.Length; draw++)
        {
            for (var g = 0; g < x.Length; g++)
            {
                var level2 = scale * scale * (1 - (0.3 * x[g])) * (1 - (0.3 * x[g]));
                var slope2 = 0.16 * scale * scale * x[g] * x[g];
                var expected = Math.Log(NormalDistribution.Standard.CumulativeProbability(means[draw] / Math.Sqrt(1 + level2 + slope2)));
                Assert.Equal(expected, values[(draw * x.Length) + g], 1e-6);
            }
        }
    }

    // One person has all the readings. Each comes from one part of a mixture, such as a precise or a coarse instrument, so
    // the closed form adds up every choice of parts. The second person has no reading. Where the chain starts at the mean,
    // one step of warmup keeps it there, in the narrow peak.
    private static double[] AverageAMixture(double[] x, double[] y, PlaneMixtureIntegralTests.Part[] parts, ulong seed,
        bool startAtZero = false, string form = "pairs", double dependence = 0, int draws = 5)
    {
        var people = People(new int[y.Length], 2);
        var model = new Model();
        var level = model.ParameterBy("level", new Normal(0, 1), people);
        var slope = model.ParameterBy("slope", new Normal(dependence * level, Math.Sqrt(1 - (dependence * dependence))), people);
        var center = level[people] + (x * slope[people]);
        Expr[] terms = [.. parts.Select(part => double.IsInfinity(part.Freedom)
            ? new Normal(center + part.Shift, part.Deviation).LogDensities(y)
            : new StudentT(part.Freedom, center + part.Shift, part.Deviation).LogDensities(y))];
        double[] weights = [.. parts.Select(part => Math.Log(part.Weight))];
        var rows = form switch
        {
            "pairs" => terms.Select((term, p) => term + weights[p]).Aggregate(Functions.LogAddExp),
            // The last part has a weight of its own, and the others share the rest.
            "nested" => Functions.LogAddExp(
                terms[..^1].Select((term, p) => term + (weights[p] - Math.Log(1 - parts[^1].Weight))).Aggregate(Functions.LogAddExp)
                    + Math.Log(1 - parts[^1].Weight),
                terms[^1] + weights[^1]),
            // One vector for each reading.
            _ => Enumerable.Range(0, y.Length).Select(row => Functions.LogSumExp(terms.Select((term, p) =>
                (Expr)(term[(ReadOnlySpan<int>)[row]] + weights[p])).Aggregate((a, b) => Functions.Concat(a, b))))
                .Aggregate((a, b) => Functions.Concat(a, b)),
        };
        model.ObserveLogLikelihoods("y", rows, LikelihoodKind.Density, y);
        var fit = startAtZero
            ? model.Sample(new NutsOptions(seed) { Chains = 1, Warmup = 1, Draws = draws, InitialStepSize = 1 }, [new double[4]], Token)
            : model.Sample(new NutsOptions(seed) { Chains = 1, Warmup = 100, Draws = draws }, cancellationToken: Token);
        return Values(model.LogLikelihood(fit, "y", ["level", "slope"], cancellationToken: Token));
    }

    private static void CheckAMixture(double[] x, double[] y, PlaneMixtureIntegralTests.Part[] parts, double[] values,
        double tolerance = 1e-6)
    {
        var expected = PlaneMixtureIntegralTests.ClosedForm(
            [.. x.Select((slope, row) => new PlaneMixtureIntegralTests.Row(slope, y[row], parts))]);
        Assert.All(values, value => Assert.Equal(expected, value, tolerance));
    }

    // The wide part is far below the peak but holds more, so leaving it out would give the wrong average.
    [Theory]
    [InlineData(0.1)]
    [InlineData(0.01)]
    [InlineData(1e-6)]
    [InlineData(1e-11)]
    public void ANarrowRidgeOnAWideOneMatchesItsClosedForm(double precise)
    {
        PlaneMixtureIntegralTests.Part[] parts = [new(0.5, 0, precise), new(0.5, 0, 1)];
        // With a deviation of 1e-11, rounding a reading near one changes its density by about 1e-6.
        CheckAMixture([1], [0], parts, AverageAMixture([1], [0], parts, seed: 8, startAtZero: true), 5e-6);
    }

    // The prior pulls the wide part toward zero, so its top is not on the narrow ridge. With two readings there are two
    // ridges, and a peak where they cross.
    [Theory]
    [InlineData(1, 0.01)]
    [InlineData(1, 0.001)]
    [InlineData(2, 0.01)]
    [InlineData(2, 0.001)]
    public void ANarrowRidgeOnTheSideOfAWideOneMatchesItsClosedForm(int readings, double precise)
    {
        PlaneMixtureIntegralTests.Part[] parts = [new(0.5, 0, precise), new(0.5, 0, 1)];
        double[] x = readings == 1 ? [1] : [0, 1];
        double[] y = readings == 1 ? [1] : [1, 1];
        CheckAMixture(x, y, parts, AverageAMixture(x, y, parts, seed: 4, draws: 40));
    }

    // Away from its top, a Student t part looks wide, so the points do not show how narrow it is.
    [Theory]
    [InlineData(1e-3)]
    [InlineData(1e-6)]
    public void ANarrowRidgeWithLongTailsMatchesAnIntegral(double precise)
    {
        PlaneMixtureIntegralTests.Part[] parts = [new(0.3, 0, precise, Freedom: 5), new(0.7, 0, 1)];
        var expected = PlaneMixtureIntegralTests.AddUpPoints(new PlaneMixtureIntegralTests.Row(0.7, 1, parts));
        Assert.All(AverageAMixture([0.7], [1], parts, seed: 4, draws: 40), value => Assert.Equal(expected, value, 1e-6));
    }

    [Fact]
    public void ANarrowRidgeWithVeryLongTailsIsReported()
    {
        PlaneMixtureIntegralTests.Part[] parts = [new(0.3, 0, 1e-6, Freedom: 2), new(0.7, 0, 1)];
        var error = Assert.Throws<ArithmeticException>(() => AverageAMixture([0.7], [1], parts, seed: 4));
        Assert.Contains("did not settle at chain 0, draw 0", error.Message, StringComparison.Ordinal);
    }

    // At these spacings the ripple can fit the points, which then see only the tops of the ripple.
    [Theory]
    [InlineData(0.125, 1721)]
    [InlineData(0.135, 1721)]
    [InlineData(0.3, 1)]
    [Trait("Tier", "Slow")]
    public void ARippleThatFitsThePointsIsNotMissed(double notch, ulong seed)
    {
        var parts = PlaneMixtureIntegralTests.Notches(notch);
        CheckAMixture([1], [0], parts, AverageAMixture([1], [0], parts, seed, draws: 8), 1e-5);
    }

    // Two of the six readings are far from the line of the others.
    [Fact]
    public void ReadingsWithOutliersMatchTheirClosedForm()
    {
        PlaneMixtureIntegralTests.Part[] parts = [new(0.95, 0, 0.1), new(0.05, 0, 1)];
        double[] x = [-1, -0.6, -0.2, 0.2, 0.6, 1];
        double[] y = [0.1, 0.3, 2.4, 0.5, -0.6, 0.9];
        CheckAMixture(x, y, parts, AverageAMixture(x, y, parts, seed: 1721));
    }

    // The model can add up the same parts in other ways.
    [Theory]
    [InlineData("nested")]
    [InlineData("vectors")]
    public void AMixtureInAnotherFormMatchesItsClosedForm(string form)
    {
        PlaneMixtureIntegralTests.Part[] parts = [new(0.3, 0.4, 0.002), new(0.3, -1.1, 0.01), new(0.4, 0, 1)];
        double[] x = [-0.5, 1];
        double[] y = [0.2, 0.7];
        CheckAMixture(x, y, parts, AverageAMixture(x, y, parts, seed: 1721, form: form, draws: 10));
    }

    // One of two people has one reading of 1, and the model calculates its likelihood from a narrow and a wide density.
    private static double[] AverageAReading(Func<Expr, Expr, Expr, Expr> likelihood)
    {
        var people = People([0], 2);
        var model = new Model();
        var level = model.ParameterBy("level", new Normal(0, 1), people);
        var slope = model.ParameterBy("slope", new Normal(0, 1), people);
        var mean = level[people] + slope[people];
        double[] y = [1];
        var rows = likelihood(mean, new Normal(mean, 1e-5).LogDensities(y), new Normal(mean + 1, 1).LogDensities(y));
        model.ObserveLogLikelihoods("y", rows, LikelihoodKind.Density, y);
        var fit = model.Sample(new NutsOptions(4) { Chains = 1, Warmup = 100, Draws = 20 }, cancellationToken: Token);
        return Values(model.LogLikelihood(fit, "y", ["level", "slope"], cancellationToken: Token));
    }

    // The averages of the two densities in AverageAReading. The mean has a variance of two.
    private static readonly double s_narrow = Math.Exp(-0.25) / Math.Sqrt(4 * Math.PI);
    private static readonly double s_wide = 1 / Math.Sqrt(6 * Math.PI);

    // The narrow density has a weight that is zero for a mean below 0.5, and that is where the points start.
    [Fact]
    public void ANarrowPartThatIsZeroInSomePlacesIsNotMissed()
    {
        var values = AverageAReading((mean, narrow, wide) =>
        {
            var weight = Functions.Max(0, Functions.Min(1, (4 * mean) - 2));
            // The density of a normal distribution at ten standard deviations.
            var other = -50 - (0.5 * s_logTwoPi);
            return Functions.LogAddExp(
                Functions.LogAddExp(Functions.Log(weight) + narrow, Functions.Log(1 - weight) + other), wide) - Math.Log(2);
        });
        Assert.All(values, value => Assert.Equal(Math.Log((s_narrow + s_wide) / 2), value, 1e-6));
    }

    // One part is a product of two mixtures. The first adds up to one half, and the second has the narrow density.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheOrderOfMixturesInAProductDoesNotMatter(bool isNarrowFirst)
    {
        var values = AverageAReading((mean, narrow, wide) =>
        {
            var half = Functions.LogAddExp(Functions.Log(Functions.Logistic(mean)), Functions.Log(Functions.Logistic(-mean))) - Math.Log(2);
            var both = Functions.LogAddExp(narrow, wide) - Math.Log(2);
            return Functions.LogAddExp(isNarrowFirst ? both + half : half + both, wide - Math.Log(2));
        });
        Assert.All(values, value => Assert.Equal(Math.Log((0.25 * s_narrow) + (0.75 * s_wide)), value, 1e-6));
    }

    // Two equal readings can share one calculation. The likelihood is then the square of a mixture, and one narrow and one
    // wide density multiply to a narrow peak too.
    [Fact]
    public void AMixtureThatCountsTwiceMatchesItsClosedForm()
    {
        PlaneMixtureIntegralTests.Part[] parts = [new(0.5, 0, 1e-4), new(0.5, 0.3, 1)];
        var people = People([0, 0], 2);
        var model = new Model();
        var level = model.ParameterBy("level", new Normal(0, 1), people);
        var slope = model.ParameterBy("slope", new Normal(0, 1), people);
        var mean = level[people] + (0.8 * slope[people]);
        double[] y = [1, 1];
        var rows = parts.Select(part => new Normal(mean + part.Shift, part.Deviation).LogDensities(y) + Math.Log(part.Weight))
            .Aggregate(Functions.LogAddExp);
        model.ObserveLogLikelihoods("y", rows[(ReadOnlySpan<int>)[0, 0]], LikelihoodKind.Density, y);
        var fit = model.Sample(new NutsOptions(4) { Chains = 1, Warmup = 100, Draws = 20 }, cancellationToken: Token);
        CheckAMixture([0.8, 0.8], y, parts, Values(model.LogLikelihood(fit, "y", ["level", "slope"], cancellationToken: Token)));
    }

    // A person changes between two states, with readings of a different precision. The likelihood adds up every path of
    // states, step by step, and each step uses both sums of the last one twice.
    private static double[] AverageAPath(double[] x, double[] y, double[] deviations, double stay)
    {
        var people = People([0], 2);
        var model = new Model();
        var level = model.ParameterBy("level", new Normal(0, 1), people);
        var slope = model.ParameterBy("slope", new Normal(0, 1), people);
        Expr[]? last = null;
        for (var t = 0; t < y.Length; t++)
        {
            var before = last;
            var mean = level[people] + (x[t] * slope[people]);
            double[] reading = [y[t]];
            last = [.. deviations.Select((deviation, state) => new Normal(mean, deviation).LogDensities(reading) + (before is null
                ? (Expr)Math.Log(0.5)
                : Functions.LogAddExp(before[state] + Math.Log(stay), before[1 - state] + Math.Log(1 - stay))))];
        }

        model.ObserveLogLikelihoods("y", Functions.LogAddExp(last![0], last[1]), LikelihoodKind.Density, [0.0]);
        var fit = model.Sample(new NutsOptions(1721) { Chains = 1, Warmup = 100, Draws = 10 }, cancellationToken: Token);
        return Values(model.LogLikelihood(fit, "y", ["level", "slope"], cancellationToken: Token));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.01)]
    [InlineData(1e-4)]
    public void AMixtureOfPathsMatchesItsClosedForm(double precise)
    {
        double[] x = [-1, -0.4, 0.3, 1];
        double[] y = [0.3, -0.2, 0.9, 0.6];
        var expected = AddUpPaths(x, y, [precise, 1]);
        Assert.All(AverageAPath(x, y, [precise, 1], stay: 0.9), value => Assert.Equal(expected, value, 1e-6));
    }

    private static double AddUpPaths(double[] x, double[] y, double[] deviations) =>
        Math.Log(Enumerable.Range(0, 1 << y.Length).Sum(path =>
        {
            int[] states = [.. y.Select((_, t) => (path >> t) & 1)];
            var changes = states.Skip(1).Where((state, t) => state != states[t]).Count();
            return Math.Exp(PlaneMixtureIntegralTests.ClosedForm([.. states.Select((state, t) =>
                new PlaneMixtureIntegralTests.Row(x[t], y[t], [new(1, 0, deviations[state])]))]))
                * 0.5 * Math.Pow(0.9, states.Length - 1 - changes) * Math.Pow(0.1, changes);
        }));

    // With this many steps, there are too many paths to give any of them points of its own.
    private static readonly double[] s_steps = [-1, -0.8, -0.6, -0.4, -0.2, 0, 0.2, 0.4, 0.6, 0.8];

    // Different paths have separate peaks here. A search for narrow parts must not take them for long tails.
    [Theory]
    [InlineData(0.3)]
    [InlineData(0.1)]
    public void AMixtureOfTooManyPathsToSplitMatchesItsClosedForm(double precise)
    {
        double[] y = [2.24, -0.22, 0.94, 1, 1.91, -0.05, 2.05, -1.95, -1.05, -1.94];
        var expected = AddUpPaths(s_steps, y, [precise, 1]);
        Assert.All(AverageAPath(s_steps, y, [precise, 1], stay: 0.9), value => Assert.Equal(expected, value, 1e-6));
    }

    [Fact]
    public void ANarrowPartOfAMixtureOfTooManyPathsIsReported()
    {
        // The readings are within 0.01 of a line. So paths with one or two precise readings matter, and their peaks are narrow.
        double[] y = [2.93, 2.71, 2.49, 2.28, 2.06, 1.84, 1.62, 1.4, 1.18, 0.96];
        var error = Assert.Throws<ArithmeticException>(() => AverageAPath(s_steps, y, [1e-5, 1], stay: 0.9));
        Assert.Contains("did not settle at chain 0, draw", error.Message, StringComparison.Ordinal);
    }

    // There are 2^40 paths, so the work must depend on the number of sums and not on that of the paths.
    [Fact]
    public void AMixtureOfManyPathsMatchesADenseGrid()
    {
        double[] x = [.. Enumerable.Range(0, 40).Select(t => (t - 19.5) / 20)];
        double[] y = [.. x.Select((at, t) => 0.4 + (0.7 * at) + ((t % 5 == 2 ? 2.5 : 1) * Math.Sin(2.3 * t)))];
        var sum = 0.0;
        const double Step = 0.05;
        for (var i = -80; i <= 80; i++)
        {
            for (var j = -80; j <= 80; j++)
            {
                var (level, slope) = (i * Step, j * Step);
                var (first, second) = (0.5, 0.5);
                for (var t = 0; t < y.Length; t++)
                {
                    var rest = y[t] - level - (x[t] * slope);
                    (first, second) = t == 0 ? (first, second) : ((0.9 * first) + (0.1 * second), (0.1 * first) + (0.9 * second));
                    (first, second) = (first * Math.Exp(-0.5 * rest * rest), second * Math.Exp(-0.125 * rest * rest) / 2);
                }

                sum += (first + second) * Math.Exp(-0.5 * ((level * level) + (slope * slope)));
            }
        }

        var expected = Math.Log(sum * Step * Step) - s_logTwoPi - (0.5 * y.Length * s_logTwoPi);
        Assert.All(AverageAPath(x, y, [1, 2], stay: 0.9), value => Assert.Equal(expected, value, 1e-6));
    }

    // If the mean of the slope depends on the level, the two have a joint normal prior. In terms of the level and the rest
    // of the slope, a reading at x has the coefficients 1 + dependence x and root x, so divide the reading by the first.
    [Theory]
    [InlineData(-0.9)]
    [InlineData(0.6)]
    public void AMixtureWithDependentEffectsMatchesItsClosedForm(double dependence)
    {
        const double X = 0.8;
        const double Y = 0.7;
        PlaneMixtureIntegralTests.Part[] parts = [new(0.5, 0, 1e-4), new(0.5, 0, 1)];
        var values = AverageAMixture([X], [Y], parts, seed: 1721, dependence: dependence, draws: 20);
        var (level, rest) = (1 + (dependence * X), Math.Sqrt(1 - (dependence * dependence)) * X);
        var expected = PlaneMixtureIntegralTests.ClosedForm(
            [new(rest / level, Y / level, [.. parts.Select(part => part with { Deviation = part.Deviation / level })])]) - Math.Log(level);
        Assert.All(values, value => Assert.Equal(expected, value, 1e-6));
    }

    [Fact]
    public void TheSpreadOfOneEffectCanDependOnTheOther()
    {
        var model = new Model();
        var people = People([0, 0, 1], 2);
        double[] x = [0, 1, 1];
        double[] y = [0.4, 1.6, -0.8];
        var level = model.ParameterBy("level", new Normal(0, 1), people);
        var slope = model.ParameterBy("slope", new Normal(0.5, Functions.Exp(0.5 * level)), people);
        model.Observe("y", new Normal(level[people] + (x * slope[people]), 0.5), y);
        var fit = model.Sample(new NutsOptions(1602) { Chains = 1, Warmup = 100, Draws = 3 }, cancellationToken: Token);
        var values = Values(model.LogLikelihood(fit, "y", ["level", "slope"], cancellationToken: Token));
        for (var g = 0; g < 2; g++)
        {
            // Given the level, the slope has a normal prior and the rows are normal. So only the level needs a grid.
            int[] rows = g == 0 ? [0, 1] : [2];
            var sum = 0.0;
            for (var k = -900; k <= 900; k++)
            {
                var u = 0.01 * k;
                double[] residuals = [.. rows.Select(row => y[row] - u - (0.5 * x[row]))];
                sum += 0.01 * Math.Exp((-0.5 * ((u * u) + s_logTwoPi))
                    + MultivariateNormal(residuals, [.. rows.Select(row => x[row])], 0, Math.Exp(0.5 * u), 0, 0.5));
            }

            for (var draw = 0; draw < 3; draw++)
            {
                Assert.Equal(Math.Log(sum), values[(draw * 2) + g], 1e-6);
            }
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(0.3)]
    [InlineData(1.2)]
    [InlineData(4)]
    public void ASlopeWithoutSpreadGivesTheAverageOverTheLevel(double levelScale)
    {
        // Nothing else is unknown, so each average is the same at every draw of any of the models.
        var expected = Averages("none", ["level"]);
        foreach (var slope in (string[])["zero", "tiny"])
        {
            var values = Averages(slope, ["level", "slope"]);
            Assert.Equal(expected.Length, values.Length);
            Assert.All(values, (value, i) => Assert.Equal(expected[i], value, 1e-6));
        }

        double[] Averages(string slope, string[] averageOver)
        {
            var (group, x, count) = Counts();
            var people = People(group, 24);
            var model = new Model();
            var level = model.ParameterBy("level", new Normal(0.2, levelScale), people);
            var logOdds = level[people] + (Expr.Constant(0.4) * x);
            if (slope == "zero")
            {
                logOdds += x * model.Deterministic("slope", 0 * model.ParameterBy("z", new Normal(0, 1), people))[people];
            }
            else if (slope == "tiny")
            {
                logOdds += x * model.ParameterBy("slope", new Normal(0, 1e-9), people)[people];
            }

            model.Observe("y", new Binomial(Functions.Logistic(logOdds)),
                Response.Binomial(count, [.. Enumerable.Repeat(10, count.Length)]));
            var fit = model.Sample(new NutsOptions(1603) { Chains = 1, Warmup = 100, Draws = 2 }, cancellationToken: Token);
            return Values(model.LogLikelihood(fit, "y", averageOver, cancellationToken: Token));
        }
    }

    [Theory]
    [InlineData("level")]
    [InlineData("level", "slope")]
    public void TheNumberOfWorkersDoesNotChangeABit(params string[] averageOver)
    {
        ArgumentNullException.ThrowIfNull(averageOver);
        var (group, x, count) = Counts();
        var people = People(group, 24);
        var model = new Model();
        var trend = model.Parameter("trend", new Normal(0, 1));
        var scale = model.Parameter("scale", new HalfNormal(1));
        var logOdds = (trend * x) + model.ParameterBy("level", new Normal(0, scale), people)[people];
        if (averageOver.Length == 2)
        {
            logOdds += x * model.ParameterBy("slope", new Normal(0, 0.8), people)[people];
        }

        model.Observe("y", new Binomial(Functions.Logistic(logOdds)), Response.Binomial(count, [.. Enumerable.Repeat(10, count.Length)]));
        var fit = model.Sample(new NutsOptions(1604) { Chains = 2, Warmup = 100, Draws = 20 }, cancellationToken: Token);
        var one = Values(model.LogLikelihood(fit, "y", averageOver, workers: 1, Token));
        foreach (var workers in (int[])[2, 8, 1000])
        {
            Assert.Equal(one, Values(model.LogLikelihood(fit, "y", averageOver, workers, Token)));
        }

        if (averageOver.Length == 1)
        {
            Assert.Equal(one, Values(model.LogLikelihood(fit, "y", "level", Token)));
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData("level")]
    [InlineData("level", "slope")]
    public void TheErrorNamesTheFirstDrawThatDoesNotSettle(params string[] averageOver)
    {
        ArgumentNullException.ThrowIfNull(averageOver);
        // The density jumps where the level is zero, but only in draws where the switch is above one.
        var model = new Model();
        var people = People([0, 1], 2);
        var on = model.Parameter("on", new Normal(0, 1));
        var level = model.ParameterBy("level", new Normal(0, 1), people);
        var center = averageOver.Length == 1 ? level[people] : level[people] + model.ParameterBy("slope", new Normal(0, 1), people)[people];
        var noise = new CustomDistribution("Jump", DistributionSupport.Real, [center, level[people], on], (y, inputs) =>
            (-0.5 * (y - inputs[0]) * (y - inputs[0])) + (Step(inputs[1]) * Step(inputs[2] - 1)));
        model.Observe("y", noise, [0.1, -0.2]);
        // Systems round differently, so they get different draws. Take the first seed with a good draw before a bad one.
        var (fit, draw) = Enumerable.Range(0, 20).Select(i =>
        {
            var fit = model.Sample(new NutsOptions(1605 + (ulong)i) { Chains = 2, Warmup = 100, Draws = 20 }, cancellationToken: Token);
            return (Fit: fit, Draw: Array.FindIndex(fit["on"].Draws(), value => value > 1));
        }).First(run => run.Draw > 0);
        var where = averageOver.Length == 1 ? "'level[0]'" : "'level[0]' and 'slope[0]'";
        foreach (var workers in (int[])[1, 8])
        {
            var error = Assert.Throws<ArithmeticException>(() => model.LogLikelihood(fit, "y", averageOver, workers, Token));
            Assert.Contains($"over {where} did not settle at chain {draw / 20}, draw {draw % 20}.", error.Message, StringComparison.Ordinal);
        }

        static Expr Step(Expr value) => Functions.Max(0, Functions.Min(1, 1e12 * value));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void ACanceledCallThrowsTheCallersToken(int workers)
    {
        var people = People(s_codes, 4);
        var model = new Model();
        var level = model.ParameterBy("level", new Normal(0, 1), people);
        var slope = model.ParameterBy("slope", new Normal(0, 1), people);
        model.Observe("y", new Normal(level[people] + (s_x * slope[people]), 1), s_y);
        var fit = model.Sample(new NutsOptions(1606) { Chains = 1, Warmup = 20, Draws = 8 }, cancellationToken: Token);
        using var source = new CancellationTokenSource();
        source.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => model.LogLikelihood(fit, "y", ["level", "slope"], workers, source.Token));
        Assert.Equal(source.Token, error.CancellationToken);
    }

    public static TheoryData<string, string[], string> Refused => new()
    {
        { "plain", [], "Name one or two effects, not 0" },
        { "plain", ["level", "slope", "mean"], "Name one or two effects, not 3" },
        { "plain", ["level", " "], "The name of an effect is missing" },
        { "plain", ["level", "nothing"], "no parameter or calculation named 'nothing'" },
        { "plain", ["level", "mean"], "'mean' is a single value" },
        { "plain", ["level", "level"], "'level' is named twice" },
        { "slopes", ["person.slope1.effect", "person.slope1.effect"], "'person.slope1.effect' is named twice" },
        { "plain", ["level", "double"], "'level', 'double' are the same effect" },
        { "plain", ["level", "spare"], "No row of 'y' depends on 'spare'" },
        { "plain", ["level"], "'y' also depends on 'slope', which has separate values for the groups of 'level'. Name both effects" },
        { "notNormal", ["level", "slope"], "'slope' does not have a normal prior" },
        { "truncated", ["level", "slope"], "'slope' does not have a normal prior" },
        { "zeros", ["level", "slope"], "Row 2 of 'y' does not depend on 'slope'. Each row needs one value of each effect" },
        { "classes", ["level", "slope"], "Both effects must have the same groups" },
        { "third", ["level", "slope"], "'y' also depends on 'third', which has separate values for the groups of 'level' and 'slope'" },
        { "thirdInPrior", ["level", "slope"], "'y' also depends on 'third', which has separate values for the groups of 'level' and 'slope'" },
        { "neighbor", ["level", "slope"], "The prior of 'slope' for one group depends on 'level[0]', which belongs to another group" },
        { "total", ["level", "slope"], "The prior of 'slope' for one group depends on 'level[0]', which belongs to another group" },
        { "otherResponse", ["level", "slope"], "Another response, prior or factor of the density also depends on 'level' and 'slope'" },
        { "otherPrior", ["level", "slope"], "Another response, prior or factor of the density also depends on 'level' and 'slope'" },
        { "slopes", ["person.slope1.effect", "person.slope2.effect"], "'person.slope2.effect' has several values for each group" },
        { "slopes", ["person.slope1.z", "person.slope2.z"], "'y' also depends on 'person.intercept.z'" },
    };

    [Theory]
    [MemberData(nameof(Refused))]
    public void AModelThatDoesNotFitIsRefused(string reason, string[] averageOver, string message)
    {
        var people = People(s_codes, 4);
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 1));
        Expr rows;
        if (reason == "slopes")
        {
            double[] square = [.. s_x.Select(x => x * x)];
            var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", s_x).Continuous<double>("square", square).Build();
            var spec = new RegressionSpec(design, Response.Gaussian(s_y), Link.Identity).WithVarying(people, design);
            HalfNormal[] scales = [new(1), new(1), new(1)];
            rows = model.GroupEffects("person", spec.Varying[0], GaussianGroupPrior.Correlated(scales, CorrelationPrior.Lkj(2))).Contribution;
        }
        else
        {
            var level = model.ParameterBy("level", new Normal(0, 1), people);
            model.Deterministic("double", 2 * level);
            model.ParameterBy("spare", new Normal(0, 1), people);
            Expr center = reason switch
            {
                "thirdInPrior" => model.ParameterBy("third", new Normal(0, 1), people),
                "neighbor" => level[(ReadOnlySpan<int>)[1, 2, 0, 3]],
                "total" => Functions.Sum(level),
                _ => 0.5 * level,
            };
            int[] codes = reason == "classes" ? [0, 0, 1, 1, 0, 1, 1, 0] : s_codes;
            var slope = model.Parameter("slope", reason switch
            {
                "notNormal" => new StudentT(4, center, 1),
                "truncated" => new Truncated(new Normal(center, 1), lower: 0),
                _ => new Normal(center, 1),
            }, new Dimension("person", 4));
            rows = level[people] + (reason == "zeros" ? Functions.Dot(Columns(row => s_x[row]), slope) : s_x * slope[codes]);
            switch (reason)
            {
                case "third":
                    rows += s_x * model.ParameterBy("third", new Normal(0, 1), people)[people];
                    break;
                case "otherResponse":
                    model.Observe("second", new Normal(slope, 1), [0.0, 0, 0, 0]);
                    break;
                case "otherPrior":
                    model.Parameter("next", new Normal(level[1], 1));
                    break;
            }
        }

        model.Observe("y", new Normal(mean + rows, 1), s_y);
        var fit = model.Sample(new NutsOptions(1607) { Chains = 1, Warmup = 20, Draws = 2 }, cancellationToken: Token);
        var error = Assert.Throws<ArgumentException>(nameof(averageOver),
            () => model.LogLikelihood(fit, "y", averageOver, cancellationToken: Token));
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OneEffectIsRefusedIfItsPriorNeedsAnotherEffectOfTheGroup()
    {
        // The rows use only the effect. A new group would still need a center of its own.
        var people = People(s_codes, 4);
        var model = new Model();
        var center = model.ParameterBy("center", new Normal(0, 1), people);
        var effect = model.ParameterBy("effect", new Normal(center, 1), people);
        model.Observe("y", new Normal(effect[people], 1), s_y);
        var fit = model.Sample(new NutsOptions(1608) { Chains = 1, Warmup = 20, Draws = 2 }, cancellationToken: Token);
        var error = Assert.Throws<ArgumentException>("averageOver", () => model.LogLikelihood(fit, "y", "effect", Token));
        Assert.Contains("'y' also depends on 'center'", error.Message, StringComparison.Ordinal);
    }

    // The calculation of the slope uses both effects. So its name alone stands for two, and must not pass as two names.
    [Fact]
    public void ARepeatedNameOfTwoEffectsIsRefused()
    {
        var people = People(s_codes, 4);
        var model = new Model();
        var first = model.ParameterBy("first", new Normal(0, 1), people);
        var second = model.ParameterBy("second", new Normal(0, 1), people);
        var slope = model.Deterministic("slope", (0.5 * first) + (0.8 * second));
        model.Observe("y", new Normal(first[people] + (s_x * slope[people]), 1), s_y);
        var fit = model.Sample(new NutsOptions(1611) { Chains = 1, Warmup = 20, Draws = 2 }, cancellationToken: Token);
        var error = Assert.Throws<ArgumentException>("averageOver", () => model.LogLikelihood(fit, "y", ["slope", "slope"], cancellationToken: Token));
        Assert.Contains("'slope' is named twice", error.Message, StringComparison.Ordinal);
        Assert.Equal(Values(model.LogLikelihood(fit, "y", ["first", "second"], cancellationToken: Token)),
            Values(model.LogLikelihood(fit, "y", ["first", "slope"], cancellationToken: Token)));
    }

    public static TheoryData<string, int[], string> UnnamedEffects => new()
    {
        // A new group needs a new center, even if only one group has rows.
        { "center", [0, 0, 0], "'y' also depends on 'other'" },
        { "center", [2, 2, 2], "'y' also depends on 'other'" },
        { "center", [0, 1, 2], "'y' also depends on 'other'" },
        { "rows", [0, 0, 0], "'y' also depends on 'other'" },
        // The keys are the same but have another order.
        { "reversedRows", [0, 0, 0], "'y' also depends on 'other'" },
        // The other effect has the same dimension by name, but no keys.
        { "namedRows", [1, 1, 1], "'y' also depends on 'other'" },
        // A total over all groups makes each group use every value.
        { "centerLessMean", [0, 1, 2], "'y' also depends on 'other'" },
        { "rowsLessMean", [0, 1, 2], "'y' also depends on 'other'" },
        { "rowsLessFirst", [0, 1, 2], "'y' also depends on 'other'" },
        { "centerContrast", [0, 1, 2], "'y' also depends on 'other'" },
        { "rowsContrast", [0, 1, 2], "'y' also depends on 'other'" },
        // Each person has a set of proportions.
        { "rowsProportions", [0, 1, 2], "'y' also depends on 'other'" },
        { "rowsProportions", [1, 1, 1], "'y' also depends on 'other'" },
        { "rowsProportionsLessMean", [0, 1, 2], "'y' also depends on 'other'" },
        { "centerProportions", [2, 2, 2], "'y' also depends on 'other'" },
        { "centerProportionsLessMean", [0, 1, 2], "'y' also depends on 'other'" },
        // Each person has a share of one total. The last share has no coordinate of its own.
        { "rowsShares", [0, 1, 2], "'y' also depends on 'other'" },
        { "rowsShares", [2, 2, 2], "'y' also depends on 'other'" },
        { "centerShares", [2, 2, 2], "'y' also depends on 'other'" },
        // The effects of all people add up to zero, so each one depends on every sampled value.
        { "rowsZeroSum", [0, 1, 2], "'y' also depends on 'other', which has effects that add up to zero" },
        { "rowsZeroSum", [1, 1, 1], "'y' also depends on 'other', which has effects that add up to zero" },
        { "rowsZeroSumLessFirst", [0, 1, 2], "'y' also depends on 'other', which has effects that add up to zero" },
        { "centerZeroSum", [0, 1, 2], "'y' also depends on 'other', which has effects that add up to zero" },
        { "centerZeroSum", [2, 2, 2], "'y' also depends on 'other', which has effects that add up to zero" },
        { "rowsZeroSumEffectScale", [0, 1, 2], "'y' also depends on 'other', which has effects that add up to zero" },
        { "centerZeroSumEffectScale", [0, 1, 2], "'y' also depends on 'other', which has effects that add up to zero" },
    };

    // The model has three groups and three rows. One or two effects have names, and 'other' has none.
    [Theory]
    [MemberData(nameof(UnnamedEffects))]
    public void AnUnnamedEffectOfTheGroupsIsRefused(string use, int[] codes, string message)
    {
        ArgumentNullException.ThrowIfNull(use);
        double[] contrast = [2, -1, -1, -1, 2, -1, -1, -1, 2];
        foreach (var averageOver in (string[][])[["level"], ["level", "slope"]])
        {
            var people = People(codes, 3);
            var model = new Model();
            var other = use switch
            {
                "reversedRows" => model.ParameterBy("other", new Normal(0, 1),
                    GroupIndex.Create(Series.Create(codes, name: "person"), [2, 1, 0])),
                "namedRows" => model.Parameter("other", new Normal(0, 1), new Dimension("person", 3)),
                "rowsShares" or "centerShares" => model.Proportions("other", new Dirichlet(2, 3, 4), new Dimension("person", 3)),
                _ when use.Contains("ZeroSum", StringComparison.Ordinal) =>
                    model.ZeroSumEffects("other", 0.7, Dimension.ForGroups(people), use.EndsWith("EffectScale", StringComparison.Ordinal)
                        ? ZeroSumCoordinates.EffectScale : ZeroSumCoordinates.StandardNormal),
                _ when use.Contains("Proportions", StringComparison.Ordinal) =>
                    model.ProportionsBy("other", new Dirichlet(2, 3), people)[1],
                _ => model.ParameterBy("other", new Normal(0, 1), people),
            };
            var values = use switch
            {
                _ when use.EndsWith("LessMean", StringComparison.Ordinal) => other - (Functions.Sum(other) / 3),
                _ when use.EndsWith("LessFirst", StringComparison.Ordinal) => other - other[0],
                "centerContrast" or "rowsContrast" => Functions.Dot(
                    new System.Numerics.Tensors.ReadOnlyTensorSpan<double>(contrast, [3, 3]), other),
                _ => other,
            };
            var inPrior = use.StartsWith("center", StringComparison.Ordinal);
            var level = model.ParameterBy("level", inPrior ? new Normal(values, 1) : new Normal(0, 1), people);
            var rows = level[people];
            if (averageOver.Length == 2)
            {
                rows += new[] { -1.0, 0, 1 } * model.ParameterBy("slope", new Normal(0, 1), people)[people];
            }

            if (!inPrior)
            {
                rows += values[(ReadOnlySpan<int>)[.. codes.Select(code => use == "reversedRows" ? 2 - code : code)]];
            }

            model.Observe("y", new Normal(rows, 1), [0.2, -0.4, 0.9]);
            var fit = model.Sample(new NutsOptions(1612) { Chains = 1, Warmup = 20, Draws = 2 }, cancellationToken: Token);
            var error = Assert.Throws<ArgumentException>(nameof(averageOver),
                () => model.LogLikelihood(fit, "y", averageOver, cancellationToken: Token));
            Assert.Contains(message, error.Message, StringComparison.Ordinal);
        }
    }

    // The effects of the items, or of the people that someone rates, stay the same for a new person. Only their own effect
    // is averaged, so the exact density is that of a normal distribution. In the last case each person is rated by one other.
    [Theory]
    [InlineData("item", new[] { 0, 1, 0, 1, 0, 1 }, ZeroSumCoordinates.StandardNormal)]
    [InlineData("person", new[] { 1, 2, 0, 2, 0, 1 }, ZeroSumCoordinates.StandardNormal)]
    [InlineData("person", new[] { 1, 1, 2, 2, 0, 0 }, ZeroSumCoordinates.StandardNormal)]
    [InlineData("item", new[] { 0, 1, 0, 1, 0, 1 }, ZeroSumCoordinates.EffectScale)]
    [InlineData("person", new[] { 1, 2, 0, 2, 0, 1 }, ZeroSumCoordinates.EffectScale)]
    [InlineData("person", new[] { 1, 1, 2, 2, 0, 0 }, ZeroSumCoordinates.EffectScale)]
    public void ZeroSumEffectsOfSomethingElseMatchTheExactDensity(string dimension, int[] others, ZeroSumCoordinates coordinates)
    {
        ArgumentNullException.ThrowIfNull(others);
        double[] y = [0.1, 0.4, -0.3, 0.9, 0.2, -0.6];
        var people = People([0, 0, 1, 1, 2, 2], 3);
        var groups = dimension == "person" ? Dimension.ForGroups(people) : new Dimension(dimension, 2);
        var model = new Model();
        var other = model.ZeroSumEffects("other", 0.7, groups, coordinates);
        var level = model.ParameterBy("level", new Normal(0, 0.9), people);
        model.Observe("y", new Normal(level[people] + other[(ReadOnlySpan<int>)others], 0.5), y);
        var fit = model.Sample(new NutsOptions(1619) { Chains = 1, Warmup = 50, Draws = 1 }, cancellationToken: Token);
        var effects = new double[groups.Length];
        fit["other"].CopyDrawsTo(new System.Numerics.Tensors.TensorSpan<double>(effects, [1, 1, groups.Length]));
        foreach (var terms in new[] { model.LogLikelihood(fit, "y", "level", Token),
            model.LogLikelihood(fit, "y", ["level"], cancellationToken: Token) })
        {
            var values = Values(terms);
            for (var g = 0; g < 3; g++)
            {
                double[] rest = [y[2 * g] - effects[others[2 * g]], y[(2 * g) + 1] - effects[others[(2 * g) + 1]]];
                Assert.Equal(MultivariateNormal(rest, [0, 0], 0.9, 0, 0, 0.5), values[g], 1e-6);
            }
        }
    }

    // The two dimensions have the same name and length, but nothing shows which effect belongs to which person. Each effect is
    // used by one person only, so it can be their own.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ZeroSumEffectsInAnUnknownOrderAreRefused(bool hasNames)
    {
        var people = People([0, 0, 1, 1, 2, 2], 3);
        var model = new Model();
        var other = model.ZeroSumEffects("other", 0.7, hasNames ? new Dimension("person", ["C", "A", "B"]) : new Dimension("person", 3));
        var level = model.ParameterBy("level", new Normal(0, 1), people);
        model.Observe("y", new Normal(level[people] + other[(ReadOnlySpan<int>)[1, 1, 2, 2, 0, 0]], 1), [0.1, 0.4, -0.3, 0.9, 0.2, -0.6]);
        var fit = model.Sample(new NutsOptions(1620) { Chains = 1, Warmup = 20, Draws = 2 }, cancellationToken: Token);
        var error = Assert.Throws<ArgumentException>("averageOver", () => model.LogLikelihood(fit, "y", ["level"], cancellationToken: Token));
        Assert.Contains("'y' also depends on 'other'", error.Message, StringComparison.Ordinal);
    }

    // The training model has no rows of one person. Their effect still counts in the sum.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ZeroSumEffectsAreRefusedAfterARefitDropsAGroup(bool inPrior)
    {
        var people = People([0, 1, 2], 3);
        var model = new Model();
        var other = model.ZeroSumEffects("other", 0.7, Dimension.ForGroups(people));
        var level = model.ParameterBy("level", inPrior ? new Normal(other, 1) : new Normal(0, 1), people);
        model.Observe("y", new Normal(inPrior ? level[people] : level[people] + other[people], 1), [0.2, -0.4, 0.9]);
        var options = new NutsOptions(1621) { Chains = 1, Warmup = 50, Draws = 20 };
        var score = model.LogLikelihood(model.Sample(options, cancellationToken: Token), "y", Token).Loo(Token);
        var training = model.LeaveOut(score, 2, HeldOutInputHandling.KeepAsFitted).Training;
        var fit = training.Sample(options, cancellationToken: Token);
        var error = Assert.Throws<ArgumentException>("averageOver", () => training.LogLikelihood(fit, "y", "level", Token));
        Assert.Contains("'y' also depends on 'other'", error.Message, StringComparison.Ordinal);
    }

    // Every slope has the first level as its mean. With one group that has rows, this looks like the level of the same group.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APriorThatUsesOneGroupForAllIsRefused(bool repeat)
    {
        var people = People([0, 0], 2);
        var model = new Model();
        var level = model.ParameterBy("level", new Normal(0, 1), people);
        var slope = model.ParameterBy("slope", new Normal(repeat ? level[(ReadOnlySpan<int>)[0, 0]] : level[0], 1), people);
        model.Observe("y", new Normal(level[people] + (new[] { -1.0, 1 } * slope[people]), 1), [0.0, 1]);
        var fit = model.Sample(new NutsOptions(1613) { Chains = 1, Warmup = 20, Draws = 2 }, cancellationToken: Token);
        var error = Assert.Throws<ArgumentException>("averageOver",
            () => model.LogLikelihood(fit, "y", ["level", "slope"], cancellationToken: Token));
        Assert.Contains("The prior of 'slope' for one group depends on 'level[0]'", error.Message, StringComparison.Ordinal);
    }

    // Each person rates others. The ratings of a new person use the known effects of the people that they rate.
    [Fact]
    public void AnotherRoleOfTheSamePeopleIsNotAnEffectOfTheGroup()
    {
        var senders = People([0, 0, 1, 1, 2, 2], 3);
        int[] receiver = [1, 2, 0, 2, 0, 1];
        double[] y = [0.3, 1.1, -0.4, 0.8, 0.1, -0.9];
        var model = new Model();
        var sent = model.ParameterBy("sent", new Normal(0, 0.8), senders);
        var received = model.Parameter("received", new Normal(0, 1), new Dimension("person", 3));
        model.Observe("y", new Normal(sent[senders] + received[receiver], 0.7), y);
        var fit = model.Sample(new NutsOptions(1614) { Chains = 1, Warmup = 50, Draws = 5 }, cancellationToken: Token);
        var values = Values(model.LogLikelihood(fit, "y", ["sent"], cancellationToken: Token));
        for (var draw = 0; draw < 5; draw++)
        {
            for (var g = 0; g < 3; g++)
            {
                int[] rows = [2 * g, (2 * g) + 1];
                double[] residuals = [.. rows.Select(row => y[row] - fit["received"].Draws(receiver[row])[draw])];
                Assert.Equal(MultivariateNormal(residuals, [0, 0], 0.8, 0, 0, 0.7), values[(draw * 3) + g], 1e-6);
            }
        }
    }

    // The two effects number the same groups differently, and each has a value for a group without rows. The slope depends on
    // the level of the same group. Whatever the order of the names, a unit is a position in the effect declared first.
    [Fact]
    public void TheOrderOfTheNamesDoesNotChangeTheResult()
    {
        int[] first = [2, 2, 0, 0, 1];
        int[] second = [0, 0, 3, 3, 2];
        double[] x = [-1, 1, 0.5, 2, 1];
        double[] y = [0.2, 1.4, -0.7, -2.1, 0.6];
        var model = new Model();
        var level = model.Parameter("level", new Normal(0, 0.9), new Dimension("first", 4));
        var slope = model.Parameter("slope", new Normal(0.4 * level[(ReadOnlySpan<int>)[2, 3, 1, 0]], 0.6), new Dimension("second", 4));
        model.Observe("y", new Normal(level[first] + (x * slope[second]), 0.5), y);
        var fit = model.Sample(new NutsOptions(1615) { Chains = 1, Warmup = 50, Draws = 3 }, cancellationToken: Token);
        var forward = model.LogLikelihood(fit, "y", ["level", "slope"], cancellationToken: Token);
        var backward = model.LogLikelihood(fit, "y", ["slope", "level"], cancellationToken: Token);
        Assert.Equal([2, 0, 1], forward.Units);
        Assert.Equal(forward.Units, backward.Units);
        var values = Values(forward);
        Assert.Equal(values, Values(backward));
        var slopeScale = Math.Sqrt((0.4 * 0.4 * 0.9 * 0.9) + (0.6 * 0.6));
        for (var i = 0; i < values.Length; i++)
        {
            var group = forward.Units[i % 3];
            int[] rows = [.. Enumerable.Range(0, 5).Where(row => first[row] == group)];
            Assert.Equal(MultivariateNormal([.. rows.Select(row => y[row])], [.. rows.Select(row => x[row])], 0.9, slopeScale,
                0.4 * 0.9 / slopeScale, 0.5), values[i], 1e-6);
        }
    }

    [Fact]
    public void TheArgumentsAreChecked()
    {
        var people = People(s_codes, 4);
        var model = new Model();
        var level = model.ParameterBy("level", new Normal(0, 1), people);
        model.Observe("y", new Normal(level[people], 1), s_y);
        var fit = model.Sample(new NutsOptions(1609) { Chains = 1, Warmup = 20, Draws = 2 }, cancellationToken: Token);
        Assert.Throws<ArgumentNullException>("source", () => model.LogLikelihood(null!, "y", ["level"], cancellationToken: Token));
        Assert.Throws<ArgumentException>("name", () => model.LogLikelihood(fit, " ", ["level"], cancellationToken: Token));
        Assert.Throws<ArgumentException>("name", () => model.LogLikelihood(fit, "z", ["level"], cancellationToken: Token));
        Assert.Throws<ArgumentNullException>("averageOver", () => model.LogLikelihood(fit, "y", (string[])null!, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("workers", () => model.LogLikelihood(fit, "y", ["level"], workers: 0, Token));
        // A bare default is a token, which asks for one term per row.
#pragma warning disable xUnit1051 // The overload that this call chooses is what the test checks.
        Assert.Equal(s_y.Length, model.LogLikelihood(fit, "y", default).Units.Count);
#pragma warning restore xUnit1051
    }

    /// <summary>Runs the C# code of the growth model in bayesian/Held-out-data.md. An F# test runs the F# code.</summary>
    [Fact]
    [Trait("Tier", "Slow")]
    public void TheGrowthModelOfTheGuideScoresNewChildren()
    {
        double[] scores =
        [
            19, 21, 23, 28, 11, 12, 13, 14, 13, 18, 21, 23, 13, 18, 22, 26, 13, 14, 17, 19, 20, 20, 25, 27,
            16, 17, 21, 24, 17, 21, 22, 27, 15, 17, 21, 24, 21, 25, 26, 31, 15, 20, 21, 21, 19, 17, 17, 15,
        ];
        int[] rows = [.. Enumerable.Range(0, scores.Length)];
        var score = Series.Create(scores, name: "score");
        var child = Series.Create([.. rows.Select(row => row / 4)], name: "child",
            categories: new CategorySet<int>([.. Enumerable.Range(0, 12)]));
        var term = Series.Create([.. rows.Select(row => row % 4 - 1.5)], name: "term");
        var line = Intercept + term;
        var spec = Gaussian(score).On(line + (line | child));

        var growth = new Model();
        var beta = growth.Coefficients("beta", spec.Design.Schema, new Normal(0, 20));
        var prior = GaussianGroupPrior.Correlated([new HalfNormal(5), new HalfNormal(2)], CorrelationPrior.Lkj(2));
        var children = growth.GroupEffects("child", spec.Varying[0], prior);
        var noise = growth.Parameter("noise", new HalfNormal(2));
        growth.Observe("score", spec, beta, standardDeviation: noise, varying: [children]);
        var growthFit = growth.Sample(new NutsOptions(1598), cancellationToken: Token);
        string[] effects = ["child.intercept.effect", "child.slope.effect"];
        var newChildren = growth.LogLikelihood(growthFit, "score", averageOver: effects, workers: 4, Token).Loo(Token);

        // Systems round differently, so they get different draws. 115 seeds gave −111.0 to −109.9. Twelve fits without one
        // child each, scored with the multivariate normal formula, gave −110.5.
        Assert.Equal(12, newChildren.Pointwise.Count);
        Assert.InRange(newChildren.Elpd, -112, -108.5);
        // The scores of the last child fell. Its Pareto k was at least 0.71 for every seed. In one run of ten, the k of
        // another child was also just above the limit of 0.7.
        Assert.True(newChildren.Pointwise[11].ParetoK > 0.5);
        Assert.InRange(newChildren.WarningCount, 0, 3);

        // The fitted effects make the same model look much better, with a warning for nearly every child. The seeds gave
        // −90.5 to −85.4, with at least 10 warnings.
        var fitted = growth.LogLikelihood(growthFit, "score", Token).ByGroup([.. rows.Select(row => row / 4)]).Loo(Token);
        Assert.InRange(fitted.Elpd, -94, -82);
        Assert.InRange(fitted.WarningCount, 7, 12);
    }

    private static double[] Values(PointwiseLogLikelihood terms)
    {
        var values = new double[terms.Source.Chains * terms.Source.Draws * terms.Units.Count];
        terms.AsTensorSpan().FlattenTo(values);
        return values;
    }
}
