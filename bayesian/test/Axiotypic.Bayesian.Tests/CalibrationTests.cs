// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Numerics;
using static Axiotypic.Modelling.Formulas.SeriesFormula;

namespace Axiotypic.Bayesian;

// Simulation-based calibration (Talts et al., arXiv:1804.06788). Draw parameters from the prior, simulate data from
// them, fit the model and count how many posterior draws lie below each true value. If the density and the sampler are
// right, every count from zero to the number of draws is equally likely. docs/numerical-validation.md gives the reasons
// for the design. The seed, the threshold and the sizes for the correct model were fixed before the first run. If a
// check fails, look for the cause. Another seed would hide it.
public sealed class CalibrationTests
{
    private const uint Seed = 20261222;
    private const int Groups = 4;
    private const int Draws = 19;
    private const int Bins = 10; // Each holds two of the 20 possible ranks.

    // The nominal chance that any quantity of a correct model fails. Each of the eight gets an equal share, 0.000125.
    // The chi-squared test and the thinning are approximations, so the true chance differs a little.
    private const double FalseAlarmRate = 0.001;

    // Little data for each group keeps the posterior wide, so an omitted Jacobian moves it further.
    private const double ResidualPrior = 2;
    private const double InterceptPrior = 1;
    private const double SlopePrior = 0.5;
    private static readonly double[] X = [-1, -1d / 3, 1d / 3, 1];

    private static readonly string[] Quantities =
    [
        "population intercept", "population slope", "residual scale", "intercept scale", "slope scale", "correlation",
        "slope effect of the first group", "log likelihood",
    ];

    private static readonly Settings Short = new(Datasets: 500, Warmup: 150, Thinning: 10);

    [Fact]
    public void TheHierarchicalModelIsCalibrated()
    {
        var result = Run(Short, Seed);
        Assert.True(result.Passes, result.Report);
    }

    // This error widens the posterior without moving its center, so a check of the average rank would miss it.
    // Rounding differs between platforms and changes the chains. With 500 datasets that alone could hide the error.
    [Fact]
    public void AnOmittedCorrelationJacobianFails()
    {
        var result = Run(Short with { Datasets = 1000 }, Seed, "group.correlation.logits");
        Assert.True(result.Rejects("correlation"), result.Report);
    }

    // As a group scale nears zero the likelihood levels off, so without the Jacobian the density has no finite
    // integral. The chains drift until the scale rounds to zero, and the library then refuses to return the draws.
    [Theory]
    [InlineData("group.intercept.scale")]
    [InlineData("group.slope.scale")]
    public void AnOmittedGroupScaleJacobianStopsTheRun(string parameter)
    {
        var error = Assert.Throws<AggregateException>(() => Run(Short, Seed, parameter));
        Assert.Contains(error.Flatten().InnerExceptions, e =>
            e is ArithmeticException && e.Message.Contains($"Invalid '{parameter}'", StringComparison.Ordinal));
    }

    // The scheduled workflow sets a new seed for each run. To repeat a failure, set the seed that its report gives.
    [Fact(Explicit = true)]
    public void TheHierarchicalModelIsCalibratedInALongRun()
    {
        var seed = Environment.GetEnvironmentVariable("CALIBRATION_SEED") is { Length: > 0 } text
            ? uint.Parse(text, CultureInfo.InvariantCulture)
            : Seed;
        var result = Run(new(Datasets: 4000, Warmup: 500, Thinning: 30), seed);
        Assert.True(result.Passes, result.Report);
    }

    // The data say more about this scale than about the others, so its Jacobian matters less and needs more datasets.
    [Fact(Explicit = true)]
    public void AnOmittedResidualScaleJacobianFailsInALongRun()
    {
        var result = Run(Short with { Datasets = 3000 }, Seed, "sigma");
        Assert.True(result.Rejects("residual scale"), result.Report);
    }

    // The prior is a calibrated answer for every parameter, so only the log likelihood shows that the data are unused.
    // See Modrák et al., doi:10.1214/23-BA1404.
    [Fact(Explicit = true)]
    public void OnlyTheLogLikelihoodRevealsAModelThatIgnoresItsData()
    {
        var result = Run(Short, Seed, ignoreData: true);
        foreach (var quantity in Quantities)
        {
            Assert.True(result.Rejects(quantity) == (quantity == "log likelihood"), result.Report);
        }
    }

    private static Result Run(Settings settings, uint seed, string? omittedJacobian = null, bool ignoreData = false)
    {
        var token = TestContext.Current.CancellationToken;
        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine($"Starting with seed {seed}. {settings}.");
        var ranks = new int[settings.Datasets][];
        var divergences = 0;
        Parallel.For(0, settings.Datasets, new ParallelOptions { CancellationToken = token }, i =>
        {
            try
            {
                (ranks[i], var diverged) = Rank(settings, seed, i, omittedJacobian, ignoreData, token);
                Interlocked.Add(ref divergences, diverged);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // The report below never appears, so record which dataset to repeat.
                output?.WriteLine($"Dataset {i} of seed {seed} failed. {e.GetType().Name}: {e.Message}");
                throw;
            }
        });

        var counts = Quantities.Select(_ => new int[Bins]).ToArray();
        foreach (var rank in ranks)
        {
            for (var j = 0; j < rank.Length; j++)
            {
                counts[j][rank[j] * Bins / (Draws + 1)]++;
            }
        }

        var result = new Result(seed, settings, divergences, counts);
        output?.WriteLine(result.Report);
        return result;
    }

    // Simulates and fits one dataset. The seed and the index alone determine the result.
    private static (int[] Ranks, int Divergences) Rank(Settings settings, uint seed, int index, string? omittedJacobian,
        bool ignoreData, CancellationToken token)
    {
        // Each dataset has its own stream, separate from the stream of the sampler that fits it.
        var rng = new Philox((UInt128)seed, (uint)index);
        var truth = DrawFromPrior(rng);
        var y = Simulate(truth, rng);
        var model = Build(y, ignoreData);
        ILogDensity target = omittedJacobian is null
            ? model
            : new OmittedJacobian(model, model.Parameters.Single(p => p.Name == omittedJacobian));
        var options = new NutsOptions(((ulong)seed << 32) | (uint)index)
        {
            Chains = 1,
            Warmup = settings.Warmup,
            Draws = Draws * settings.Thinning,
            MaxDegreeOfParallelism = 1,
        };
        var posterior = Posterior.From(NutsSampler.Sample(target, options, cancellationToken: token), model, token);

        var expected = Evaluate(truth, y);
        var ranks = new int[Quantities.Length];
        for (var draw = settings.Thinning - 1; draw < options.Draws; draw += settings.Thinning)
        {
            var actual = Evaluate(Read(posterior.GetDraw(0, draw)), y);
            for (var j = 0; j < ranks.Length; j++)
            {
                ranks[j] += actual[j] < expected[j] ? 1 : 0;
            }
        }

        return (ranks, posterior.Divergences);
    }

    // Everything from here to Evaluate repeats the model without using the library's own prior, transforms or density.
    // An error shared by the simulation and the fit would cancel.
    private static Values DrawFromPrior(Philox rng)
    {
        // The median of three uniform values is Beta(2, 2). That is the LKJ(2) prior for (1 + correlation) / 2.
        double[] uniform = [rng.NextDouble(), rng.NextDouble(), rng.NextDouble()];
        Array.Sort(uniform);
        var correlation = 2 * uniform[1] - 1;
        var interceptScale = InterceptPrior * Math.Abs(NextNormal(rng));
        var slopeScale = SlopePrior * Math.Abs(NextNormal(rng));
        var intercepts = new double[Groups];
        var slopes = new double[Groups];
        for (var j = 0; j < Groups; j++)
        {
            var z = NextNormal(rng);
            intercepts[j] = interceptScale * z;
            slopes[j] = slopeScale * (correlation * z + Math.Sqrt(1 - correlation * correlation) * NextNormal(rng));
        }

        return new(NextNormal(rng), NextNormal(rng), ResidualPrior * Math.Abs(NextNormal(rng)), interceptScale,
            slopeScale, correlation, intercepts, slopes);
    }

    // Rows are in group order, with one row for each value of X.
    private static double[] Simulate(Values truth, Philox rng)
    {
        var y = new double[Groups * X.Length];
        for (var i = 0; i < y.Length; i++)
        {
            y[i] = truth.Mean(i) + truth.Residual * NextNormal(rng);
        }

        return y;
    }

    // The Box-Muller transform.
    private static double NextNormal(Philox rng)
    {
        var radius = Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble()));
        return radius * Math.Cos(2 * Math.PI * rng.NextDouble());
    }

    // The values to rank, in the order of Quantities. The log likelihood omits a constant.
    private static double[] Evaluate(Values values, double[] y)
    {
        var logLikelihood = -y.Length * Math.Log(values.Residual);
        for (var i = 0; i < y.Length; i++)
        {
            var z = (y[i] - values.Mean(i)) / values.Residual;
            logLikelihood -= 0.5 * z * z;
        }

        return
        [
            values.Intercept, values.Slope, values.Residual, values.InterceptScale, values.SlopeScale,
            values.Correlation, values.Slopes[0], logLikelihood,
        ];
    }

    private static CompiledModel Build(double[] y, bool ignoreData)
    {
        string[] levels = [.. Enumerable.Range(0, Groups).Select(j => $"g{j}")];
        var x = Series.Create(Enumerable.Range(0, y.Length).Select(i => X[i % X.Length]).ToArray(), name: "x");
        var group = Series.Create(Enumerable.Range(0, y.Length).Select(i => levels[i / X.Length]).ToArray(),
            name: "group", categories: new CategorySet<string>(levels));
        var line = Intercept + x;
        var spec = Gaussian(Series.Create(y, name: "y")).On(line + (line | group));

        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 1));
        var sigma = model.HalfNormal("sigma", ResidualPrior);
        var prior = GaussianGroupPrior.Correlated([new HalfNormal(InterceptPrior), new HalfNormal(SlopePrior)],
            CorrelationPrior.Lkj(2));
        var effects = model.GroupEffects("group", spec.Varying[0], prior);
        if (!ignoreData)
        {
            model.Observe("y", spec, beta, varying: [effects], standardDeviation: sigma);
        }

        return model.Compile();
    }

    private static Values Read(PosteriorDraw draw)
    {
        return new(draw["beta", 0], draw["beta", 1], draw["sigma"], draw["group.intercept.scale"],
            draw["group.slope.scale"], draw["group.correlation"], ReadEffects("group.intercept.effect"),
            ReadEffects("group.slope.effect"));

        double[] ReadEffects(string name)
        {
            return [.. Enumerable.Range(0, Groups).Select(j => draw[name, j])];
        }
    }

    /// <summary>One set of parameter values, either true or drawn from the posterior.</summary>
    private sealed record Values(double Intercept, double Slope, double Residual, double InterceptScale,
        double SlopeScale, double Correlation, double[] Intercepts, double[] Slopes)
    {
        internal double Mean(int row)
        {
            var group = row / X.Length;
            return Intercept + Intercepts[group] + X[row % X.Length] * (Slope + Slopes[group]);
        }
    }

    /// <summary>Datasets to simulate, and the length and thinning of the one chain that fits each.</summary>
    private sealed record Settings(int Datasets, int Warmup, int Thinning);

    /// <summary>The number of ranks in each bin, for each quantity.</summary>
    private sealed class Result(uint seed, Settings settings, int divergences, int[][] counts)
    {
        private readonly double[] _p = [.. counts.Select(c => ChiSquaredTest.GoodnessOfFit<int>(c).PValue)];

        internal bool Passes => Array.TrueForAll(_p, p => p >= FalseAlarmRate / _p.Length);

        internal string Report
        {
            get
            {
                var report = new StringBuilder();
                report.AppendLine(CultureInfo.InvariantCulture, $"Seed {seed}. {settings}. {divergences} divergences.");
                report.AppendLine(CultureInfo.InvariantCulture,
                    $"Each p-value should be at least {FalseAlarmRate / _p.Length:G3}. Then the ranks, low to high:");
                for (var j = 0; j < _p.Length; j++)
                {
                    report.AppendLine(CultureInfo.InvariantCulture,
                        $"  {Quantities[j],-32} p = {_p[j],-8:G2} {string.Join(' ', counts[j])}");
                }

                return report.ToString();
            }
        }

        internal bool Rejects(string quantity)
        {
            return _p[Array.IndexOf(Quantities, quantity)] < FalseAlarmRate / _p.Length;
        }
    }

    /// <summary>A model whose density lacks the Jacobian term of one scalar parameter.</summary>
    private sealed class OmittedJacobian(CompiledModel model, ParameterBlock block) : ILogDensity
    {
        public int CoordinateCount => model.CoordinateCount;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            var density = model.Evaluate(position, gradient);
            var u = position[block.Offset];
            if (block.Transform == ParameterTransform.Log)
            {
                // The parameter is exp(u), so the term is u.
                gradient[block.Offset] -= 1;
                return density - u;
            }

            // The correlation is tanh(u / 2), so the term is -2 log cosh(u / 2) - log 2.
            gradient[block.Offset] += Math.Tanh(0.5 * u);
            return density + (2 * Math.Log(Math.Cosh(0.5 * u))) + Math.Log(2);
        }
    }
}
