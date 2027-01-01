// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using EmbeddedLaplaceTrial;
using static Axiotypic.Statistics.Bayesian.Functions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The trial in docs/bayesian-embedded-laplace.</summary>
public sealed class EmbeddedLaplaceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // With normal errors, the hidden values are normal given the data and the settings. The approximation is then exact.
    [Fact]
    public void NormalErrorsMatchTheExactCurve()
    {
        var item = Create("normal-20");
        var embedded = item.Build(Form.Embedded).Model.Compile();
        var exact = item.Build(Form.Exact).Model.Compile();
        var rng = new Philox((UInt128)2130);
        var (slopes, expected) = (new double[4], new double[4]);
        for (var i = 0; i < 20; i++)
        {
            double[] position = [.. Enumerable.Range(0, 4).Select(_ => (3 * rng.NextDouble()) - 1.5)];
            var density = exact.Evaluate(position, expected);
            Assert.Equal(density, embedded.Evaluate(position, slopes), 1e-8 * Math.Abs(density));
            var size = Math.Abs(TensorPrimitives.MaxMagnitude<double>(expected));
            Assert.All(expected.Zip(slopes), pair => Assert.Equal(pair.First, pair.Second, 1e-7 * size));
        }
    }

    // In the last case, two rows with means of their own share each hidden value.
    [Theory]
    [InlineData("poisson-20")]
    [InlineData("negative-binomial-20")]
    [InlineData("groups-5")]
    [InlineData("pairs")]
    public void TheDerivativesMatchFiniteDifferences(string name)
    {
        var (model, term) = name == "pairs"
            ? Pairs([2, 0, 1, 4], [1, 3, 2, 0], [0, 1, 3, 2], [3, 3, 1, 1], priors: true)
            : Create(name).Build(Form.Embedded);
        var check = model.CheckDerivatives(20, seed: 1, Token);
        Assert.True(check.Passed, check.ToString());
        Assert.Equal(0, term!.Failures);
    }

    // glmmTMB maximizes the same approximation without priors, so the slopes at its estimates are zero apart from the
    // tolerance of its search. Its likelihood is for single answers. It leaves out the number of orders of each count.
    [Theory]
    [InlineData("factory")]
    [InlineData("faces")]
    public void TheLikelihoodMatchesGlmmTmb(string name)
    {
        var item = ReferenceFile.Find(ReferenceFile.Load("binary_mixed.json").GetProperty("cases"), name);
        var (expected, data) = (item.GetProperty("glmmTMB"), item.GetProperty("data"));
        int[][] counts =
            [Counts(data, "failures0"), Counts(data, "successes0"), Counts(data, "failures1"), Counts(data, "successes1")];
        var orders = counts[0].Zip(counts[1]).Concat(counts[2].Zip(counts[3])).Sum(pair =>
            SpecialFunctions.LogGamma(pair.First + pair.Second + 1.0) - SpecialFunctions.LogGamma(pair.First + 1.0) -
            SpecialFunctions.LogGamma(pair.Second + 1.0));
        var slopes = new double[3];
        var value = Pairs(counts[0], counts[1], counts[2], counts[3]).Model.Compile().Evaluate(
            [Number(expected, "intercept"), Number(expected, "slope"), Number(expected, "variance")], slopes);
        Assert.Equal(Number(expected, "logLikelihood"), value - orders, 1e-6);
        Assert.All(slopes, slope => Assert.InRange(slope, -0.01, 0.01));
    }

    // Whole Newton steps from zero overshoot here, because they start where most answers are almost certain.
    [Fact]
    public void TheSearchFindsAModeFarFromItsStart()
    {
        var (model, term) = Create("groups-30").Build(Form.Embedded);
        Assert.True(double.IsFinite(model.Compile().Evaluate([7.274, 3.062], new double[2])));
        Assert.Equal(0, term!.Failures);
    }

    [Fact]
    public void AFailedSearchRejectsItsPosition()
    {
        // No search can succeed in one step, because only a second one can show that the first was enough.
        var (model, term) = Groups(maximumSteps: 1);
        Assert.False(double.IsFinite(model.Compile().Evaluate([0, 0], new double[2])));
        Assert.Equal((1, 1), (term.Searches, term.Failures));

        // Five steps are enough near the peak but not further out. Draw repeats the search for every draw that the sampler
        // kept, and throws if one fails.
        (model, term) = Groups(maximumSteps: 5);
        var fit = model.Sample(new NutsOptions(2130) { Warmup = 200, Draws = 200 }, cancellationToken: Token);
        Assert.InRange(term.Failures, 1, term.Searches / 2);
        Assert.All(term.Draw(model, fit, 1), draws => Assert.Equal(800, draws.Length));
    }

    // With normal errors, the hidden values of each draw have a known mean and covariance. Take away that mean and divide by
    // the factor of that covariance. This leaves independent standard normal values, whatever the settings.
    [Fact]
    public void DrawsOfHiddenValuesHaveTheExactDistribution()
    {
        const int Points = 5;
        double[] x = [0, 1, 2, 3.5, 5];
        double[] y = [0.3, 1.1, 0.8, -0.4, 0.2];
        var model = new Model();
        var beta = model.Parameter("beta", new Normal(0, 1));
        var length = model.Parameter("length", new LogNormal(0, 0.3));
        var sd = model.Parameter("sd", new LogNormal(0, 0.3));
        var noise = model.Parameter("noise", new LogNormal(-1, 0.3));
        var term = new EmbeddedLaplace(model, new CurveValues(x, Case.Jitter), new NormalRows(y),
            [.. Enumerable.Range(0, Points)], beta, Concat(length, sd * sd), noise * noise);
        var fit = model.Sample(new NutsOptions(2130), cancellationToken: Token);
        var hidden = term.Draw(model, fit, 2);

        var draws = hidden[0].Length;
        double[][] settings = [fit["beta"].Draws(), fit["length"].Draws(), fit["sd"].Draws(), fit["noise"].Draws()];
        var standard = new double[draws][];
        for (var draw = 0; draw < draws; draw++)
        {
            var error = settings[3][draw] * settings[3][draw];
            var total = new double[Points * Points];
            for (var i = 0; i < Points; i++)
            {
                for (var j = 0; j < Points; j++)
                {
                    var distance = (x[i] - x[j]) / settings[1][draw];
                    total[(i * Points) + j] = (settings[2][draw] * settings[2][draw] * Math.Exp(-0.5 * distance * distance)) +
                        (i == j ? Case.Jitter + error : 0);
                }
            }

            // The covariance is s² I − s⁴ (K + s² I)⁻¹, and the mean is y − β − s² (K + s² I)⁻¹ (y − β).
            var factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(total, [Points, Points]), Triangle.Lower);
            var inverse = factor.GetInverse();
            var pull = factor.Solve([.. y.Select(value => value - settings[0][draw])]);
            var covariance = new double[Points * Points];
            var gap = new double[Points];
            for (var i = 0; i < Points; i++)
            {
                gap[i] = hidden[i][draw] - (y[i] - settings[0][draw] - (error * pull[i]));
                for (var j = 0; j < Points; j++)
                {
                    covariance[(i * Points) + j] = (i == j ? error : 0) - (error * error * inverse[i, j]);
                }
            }

            standard[draw] = new double[Points];
            CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(covariance, [Points, Points]), Triangle.Lower)
                .SolveLower(gap, standard[draw]);
        }

        // Five standard errors, for 20 comparisons. A product of two standard normal values has variance one, and a square has
        // variance two.
        var limit = 5 / Math.Sqrt(draws);
        for (var i = 0; i < Points; i++)
        {
            Assert.InRange(standard.Average(values => values[i]), -limit, limit);
            for (var j = 0; j <= i; j++)
            {
                var (expected, scale) = i == j ? (1, Math.Sqrt(2)) : (0, 1);
                Assert.Equal(expected, standard.Average(values => values[i] * values[j]), scale * limit);
            }
        }
    }

    // A timing with the name of another form would mislead.
    [Theory]
    [InlineData("poisson-20", "Exact")]
    [InlineData("normal-20", "GroupMeans")]
    [InlineData("groups-5", "Waves")]
    public void ACaseRejectsAFormThatItLacks(string name, string form) =>
        Assert.Throws<ArgumentException>(nameof(form), () => Create(name).Build(Enum.Parse<Form>(form)));

    private static Case Create(string name) => Case.Create(name, AppContext.BaseDirectory);

    private static int[] Counts(JsonElement data, string name) =>
        [.. data.GetProperty(name).EnumerateArray().Select(e => e.GetInt32())];

    private static double Number(JsonElement element, string name) => element.GetProperty(name).GetDouble();

    // Yes/no answers of people in two conditions. The coordinates are the log odds in the first condition, the difference in
    // the second and the variance between people. CheckDerivatives needs priors, because it draws positions from them.
    private static Fitted Pairs(int[] no0, int[] yes0, int[] no1, int[] yes1, bool priors = false)
    {
        var people = no0.Length;
        int[] yes = [.. yes0, .. yes1];
        int[] trials = [.. no0.Concat(no1).Zip(yes, (a, b) => a + b)];
        double[] condition = [.. Enumerable.Repeat(0.0, people), .. Enumerable.Repeat(1.0, people)];
        var model = new Model();
        var intercept = priors ? model.Parameter("intercept", new Normal(0, 1)) : model.FreeParameter("intercept");
        var slope = priors ? model.Parameter("slope", new Normal(0, 1)) : model.FreeParameter("slope");
        var variance = priors ? model.Parameter("variance", new LogNormal(0, 1)) : model.FreeParameter("variance");
        var term = new EmbeddedLaplace(model, new IndependentValues(people), new BinomialRows(yes, trials),
            [.. Enumerable.Range(0, people), .. Enumerable.Range(0, people)], intercept + (slope * condition), variance);
        return new Fitted(model, term);
    }

    private static (Model Model, EmbeddedLaplace Term) Groups(int maximumSteps)
    {
        int[] yes = [0, 1, 2, 5, 7, 9, 10, 10];
        var model = new Model();
        var beta = model.Parameter("beta", new Normal(0, 2));
        var sd = model.Parameter("sd", new HalfNormal(2));
        var term = new EmbeddedLaplace(model, new IndependentValues(yes.Length),
            new BinomialRows(yes, [.. Enumerable.Repeat(10, yes.Length)]), [.. Enumerable.Range(0, yes.Length)], beta, sd * sd,
            maximumSteps: maximumSteps);
        return (model, term);
    }
}
